"""Standalone macOS test using temporary accounts and simulated AGY processes."""
import sys,os,io,json,tempfile,contextlib,time
from pathlib import Path
from unittest.mock import Mock
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import switcher_core as s
counter=0
def check(ok,description):
    global counter
    assert ok,description
    counter+=1
def quota(h,w,family='gemini'):
    return {family+'_'+k:s.quota_data(k,v/100,None) for k,v in [('5h',h),('weekly',w)] if v is not None}
with tempfile.TemporaryDirectory() as tmp:
    os.environ['HOME']=tmp
    s.ACCOUNTS_DIR=tmp
    s.MANIFEST_PATH=tmp+'/manifest.json'
    names='ABCD'
    s.save_manifest({k:dict(email=k,token_file=tmp+'/'+k) for k in names})
    for k in names:Path(tmp,k).write_text(k)
    current=['A']
    s.get_current_keychain_token=lambda:current[0]
    s.set_keychain_token=Mock(side_effect=lambda key:(current.__setitem__(0,key) or True,''))
    s.notify=Mock()
    s.play_sound=Mock()
    s._capture_antigravity_launch_args=lambda path:[]
    s.snapshot_active_account=lambda **kwargs:None
    s.refresh_token_payload_if_needed=lambda t:(t,False)
    s._launch_antigravity_macos=Mock()
    s._sync_antigravity_onboarding_email=Mock()
    s._append_switch_log=Mock()
    s._quit_antigravity_macos=Mock(side_effect=AssertionError("no forced quit"))
    s._macos_pids_matching=lambda paths:[] if 'IDE' in paths[0] else [1]
    s.get_antigravity_app_path=lambda:'/Applications/Antigravity.app'
    d=Path(tmp)/'.gemini/antigravity/conversations'
    d.mkdir(parents=True)
    f=d/'fake.db-wal'
    f.touch()
    check(not s.auto_idle(),'recent activity')
    for path in (f,d):os.utime(path,(time.time()-180,)*2)
    check(s.auto_idle(),'idle')
    s.auto_quit=Mock(return_value=True)
    settings=dict(auto_switch=True,auto_refresh=True,low_risk_mode=True,auto_threshold=5,auto_family='gemini')
    s.save_settings(settings)
    data={'A':quota(5,93),'B':quota(100,4),'C':quota(72,80),'D':quota(95,55)}
    check(s.auto_target(data,'A','gemini',5)=='C','rank by lower quota')
    check(s.auto_target(data,'A','claude',5)==None,'family isolation')
    check(s.auto_target({'B':quota(None,100)},'A','gemini',5)==None,'missing bucket')
    check(s.auto_target({'B':quota(5,100)},'A','gemini',5)==None,'borderline candidate')
    inferred=quota(100,100);inferred['_inferred_5h']=['gemini']
    check(s.auto_target({'B':inferred},'A','gemini',5)==None,'inferred')
    old=quota(0,49);old['gemini_5h']['reset_iso']='2020-01-01T00:00:00Z'
    check(s.auto_windows(old,'gemini')==[49],'expired')
    s.fetch_active_usage_via_cli=lambda known_email:None
    s.fetch_antigravity_usage=Mock(side_effect=lambda token,**kw:data.get(token,{}).copy())
    def tick():
        buf=io.StringIO()
        with contextlib.redirect_stdout(buf):
            s.print_usage_json(auto=True)
        return json.loads(buf.getvalue())
    s.save_settings(dict(settings,auto_switch=False))
    check(tick()['auto_status']=='已暂停','off')
    s.save_settings(settings)
    data['A']=quota(6,90)
    check(tick()['auto_status']=='监控中' and s.fetch_antigravity_usage.call_count==2,'normal active only')
    data['A']=quota(5,90)
    check(tick()['active_key']=='C','5h threshold switches')
    check(s.set_keychain_token.call_count==1 and s.auto_quit.call_count==1,'single switch')
    data['C']=quota(69,1)
    check(tick()['auto_status']=='切换冷却中','cooldown')
    state=Path(tmp,'auto_switch_state.json')
    state.unlink()
    data['D']=quota(2,0)
    check(tick()['auto_status'].startswith('暂无可用'),'exhausted stale excluded')
    count=s.fetch_antigravity_usage.call_count
    check(tick()['auto_status'].startswith('暂无可用') and s.fetch_antigravity_usage.call_count==count+1,'retry backoff')
    state.unlink()
    data['D']=quota(90,70)
    check(tick()['active_key']=='D','weekly triggers recovered account')
    state.unlink()
    data['D']=quota(100,0)
    data['A']=quota(44,88)
    s.auto_quit.return_value=False
    check(tick()['auto_status'].startswith('未切换') and current[0]=='D','quit denied')
    state.unlink()
    data['D']={}
    check(tick()['auto_status']=='实时额度不可用','no switch on stale current')
    s.save_settings(dict(settings,auto_family='claude',auto_threshold=15))
    data['D']=quota(15,84,'claude')
    data['B']=quota(81,93,'claude')
    s.auto_quit.side_effect=lambda path:s.save_settings(dict(settings,auto_switch=False)) or True
    check(tick()['active_key']=='D' and s.auto_quit.call_count==4,'disable during quit')
    check(s.set_keychain_token.call_count==2 and s._quit_antigravity_macos.call_count==0,'no unsafe writes')
    # Reproduce the partial HTTP response from a non-active account. Only the
    # pool reset and the previous weekly observation are available here.
    def sample(email, h, w, short_secs=12000, week_secs=200000, inferred=False, family='gemini'):
        row = quota(h, w, family)
        row['email'] = email
        for suffix, seconds in [('5h', short_secs), ('weekly', week_secs)]:
            name = family + '_' + suffix
            if name in row:
                row[name]['reset_iso'] = time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime(time.time()+seconds))
        if inferred:
            row['_inferred_5h'] = [family]
        return row

    prior = {'B':sample('B', 40, 55), 'C':sample('C', 40, 90)}
    pools = {k:sample(k, 100, None, inferred=True) for k in prior}
    def choose(row, cached=prior['B'], family='gemini'):
        return s.auto_target({'B':row}, 'A', family, 2, {'B':cached})
    check(s.auto_target(pools, 'A', 'gemini', 2, prior)=='C', 'pool plus valid weekly')
    check(s.auto_target(dict(pools,D=quota(42,40)), 'A','gemini',2,prior)=='D','prefer direct')
    check(choose(sample('B',0,None,inferred=True)) is None, 'never mask exhausted pool')
    check(choose(sample('B',100,1)) is None,'never mask low live weekly')
    check(choose(pools['B'],sample('B',90,2)) is None,'weekly threshold inclusive')
    check(choose(pools['B'],sample('B',90,99,week_secs=-1)) is None,'expired weekly')
    check(choose(pools['B'],dict(quota(90,99),email='B')) is None,'no reset proof')
    check(choose(pools['B'],prior['C']) is None,'account mismatch')
    check(choose({'email':'B'}) is None,'no cache-only target')
    check(choose(sample('B',None,55))=='B','fresh weekly with valid short cache')
    check(choose(sample('B',90,None,short_secs=-10,inferred=True)) is None,'expired live pool')
    check(choose(sample('B',90,None,short_secs=40000,inferred=True)) is None,'long horizon')
    check(choose(pools['B'],sample('B',70,22,week_secs=12000)) is None,'ambiguous reset')
    check(choose(pools['B'],sample('B',1,80,short_secs=3000,week_secs=12000)) is None,
          'weekly pool cannot hide low short balance')
    check(choose(sample('B',80,None,inferred=True,family='claude'),prior['B'],'claude') is None,
          'family mismatch')
    check(choose(sample('B',80,None,inferred=True,family='claude'),
                 sample('B',30,70,family='claude'),'claude')=='B','claude fallback')

    s.save_settings(dict(settings,auto_threshold=2))
    state.unlink(missing_ok=True)
    current[0]='A'
    s.auto_quit.side_effect=None
    s.auto_quit.return_value=True
    s.write_account_json('usage_cache.json',dict(accounts=prior,active_key='A'))
    data=dict(pools,A=quota(0,75),D={})
    s.fetch_active_usage_via_cli=lambda known_email: sample('C',98,89) if known_email=='C' else None
    result=tick()
    check(result['active_key']=='C' and result['auto_status']=='已自动切换','partial response full flow')
    check(result['accounts'][0]['gemini_5h_pct']==98,'post-switch live result')
    state.unlink()
    current[0]='A'
    s.fetch_active_usage_via_cli=lambda known_email: None
    result=tick()
    check(result['active_key']=='C' and '复核未通过' in result['auto_status'],'cache cannot verify')
    # An exhausted active pool is useful as a trigger, never as verification.
    pool = sample('A',0,77,inferred=True)
    check(s.active_windows(pool,'gemini') == [77,0], 'active inferred low signal')
    check(s.auto_windows(pool,'gemini') == [77], 'destination remains strict')
    check(s.active_windows(sample('A',0,None,short_secs=-2,inferred=True),'gemini')==[],
          'expired pool cannot trigger')
    check(s.active_windows(sample('A',0,None,short_secs=30000,inferred=True),'gemini')==[],
          'long reset cannot trigger')
    state.unlink(missing_ok=True)
    current[0]='A'
    data=dict(A=pool,B=quota(91,90),C={},D={})
    result=tick()
    check(result['active_key']=='B' and result['auto_status']=='已自动切换','pool trigger and recheck')
    trace=json.loads(Path(tmp,'auto_decisions.jsonl').read_text().splitlines()[-1])
    check(trace['verified']==[91,90] and trace['identity_ok'] and trace['target']==2,'trace')
    check(tmp not in str(trace) and 'email' not in str(trace),'anonymous trace')
    for path in (f,d):os.utime(path,(time.time()-20,)*2)
    check(not s.auto_idle() and s.auto_idle(12),'grace period on confirmed stop only')
    f.touch()
    check(not s.auto_idle(12),'recent write still blocks')
    state.unlink(missing_ok=True)
    current[0]='A'
    for path in (f,d):os.utime(path,(time.time()-180,)*2)
    s.fetch_active_usage_via_cli=Mock(side_effect=[pool,quota(61,77)])
    check(tick()['auto_status']=='等待下次复核' and current[0]=='A','quota recovered before switch')
    print(counter,'offline checks passed')
