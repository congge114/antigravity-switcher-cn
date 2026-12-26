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
    print(counter,'offline checks passed')
