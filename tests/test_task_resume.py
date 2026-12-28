"""Standalone macOS test using temporary accounts and simulated AGY processes."""
import os,sys,time,tempfile,json,subprocess,shutil,contextlib,io
from pathlib import Path
from unittest.mock import Mock,patch
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
tmp=tempfile.TemporaryDirectory(prefix='agy test ')
home=Path(tmp.name)
os.environ['HOME']=str(home)
import task_resume as r, switcher_core as s
assert r.ROOT.is_relative_to(home) and Path(s.ACCOUNTS_DIR).is_relative_to(home)
r.ACCOUNTS.mkdir(parents=True)
def save(p,data):
 p.parent.mkdir(parents=True,exist_ok=True)
 p.write_text(json.dumps(data))
save(r.ACCOUNTS/'manifest.json',{k:dict(email=k,token_file=str(home/k)) for k in 'ABCD'})
for k in 'ABCD':(home/k).write_text(k)
save(r.ACCOUNTS/'settings.json',{'low_risk_mode':True})
save(r.ACCOUNTS/'usage_cache.json',{'active_key':'A'})
save(r.BASE/'config/hooks.json',{'existing':{'enabled':True}})
subprocess.run(['/usr/bin/python3','-B',str(root/'setup_resume.py'),'--enable-for-saved-accounts'],check=True)
config=r.read(r.BASE/'config/hooks.json')
assert config['existing']['enabled']
cmd=config['agy-switch-task-resume']['PreInvocation'][0]['command']
workspace=home/'proj'
workspace.mkdir()
cid='11111111-1111-1111-1111-111111111111'
cid2='22222222-2222-2222-2222-222222222222'
def seed(uid):
 log=r.transcript(uid)
 log.parent.mkdir(parents=True,exist_ok=True)
 log.write_text('\n'.join(json.dumps(row) for row in [
 {'type':'USER_INPUT','content':'<USER_REQUEST>mock request</USER_REQUEST>UNSHARED'},
 {'type':'PLANNER_RESPONSE','content':'visible','thinking':'UNSHARED','tool_calls':[{'name':'write_file','args':{'data':'UNSHARED'}}]},
 {'type':'GENERIC','exit_code':0,'content':'UNSHARED'}]))
 return dict(conversationId=uid,transcriptPath=str(log),workspacePaths=[str(workspace)],cwd=str(workspace),modelName='claude-4',lastUserInput='mock request',invocationNum=1)
base=seed(cid)
pre='PreInvocation'
def event(name,base=base,**kwargs):
 payload=dict(base,hookEventName=name)
 payload.update(kwargs)
 return json.loads(subprocess.check_output(cmd,input=json.dumps(payload),text=True,shell=True))
def stop(reason,base=base,**kwargs):
 return event('Stop',base,terminationReason=reason,fullyIdle=True,**kwargs)
n=0
def check(value,note):
 global n
 assert value,note
 n+=1
check(len(r.read(r.ACCOUNTS/'settings.json')['resume_accounts'])==4,'scope')
event(pre,rootConversationId=cid2)
event(pre,transcriptPath=str(r.transcript(cid,'cli')))
event(pre,transcriptPath=str(r.transcript(cid,'cli').with_name('transcript_full.jsonl')))
event(pre,transcriptPath=str(r.transcript(cid2).with_name('transcript_full.jsonl')))
event(pre,transcriptPath=str(workspace/'transcript_full.jsonl'))
check(r.inspect('A')==(None,''),'unrelated filtered')
event(pre)
check(r.inspect('A')[0]['family']=='claude','model')
check(r.inspect('B')[1],'wrong source')
stop('USER_CANCELED')
compact=r.transcript(cid)
full=compact.with_name('transcript_full.jsonl')
compact.rename(full)
base['transcriptPath']=str(full)
event(pre)
real_task,hold=r.inspect('A')
check(not hold and real_task and real_task['phase']=='running','desktop full log hook')
check('mock request' in r.checkpoint(real_task) and 'UNSHARED' not in r.checkpoint(real_task),'full-only checkpoint')
stop('ERROR',error='Individual quota reached.')
check(r.inspect('A')[0]['phase']=='ready','desktop full log stop')
compact.symlink_to(full)
check(r.checkpoint(real_task) is None,'do not read a symlinked log')
compact.unlink()
seed(cid)
full.write_text(json.dumps({'type':'USER_INPUT','content':'full-only text'}))
check('full-only text' not in r.checkpoint(real_task),'prefer compact log')
event(pre)
event(pre,seed(cid2))
check('多个' in r.inspect('A')[1],'multiple')
stop('USER_CANCELED',seed(cid2))
event('PreToolUse')
check('确认' in r.inspect('A')[1],'question')
stop('ERROR',error='quota exhausted')
check(r.inspect('A')==(None,''),'question not queued')
event(pre)
event('Stop',terminationReason='ERROR',error='quota exhausted',fullyIdle=False)
check('后台' in r.inspect('A')[1],'background work')
for reason in ['NO_TOOL_CALL','USER_CANCELED','MAX_TOKEN_BUDGET_EXCEEDED','ERROR']:
 event(pre)
 stop(reason,error='network error')
 check(r.inspect('A')==(None,''),reason)
for text in ['Individual quota reached.', 'Third-party quota reached.', '5-hour third-party usage limit reached.']:
 event(pre)
 stop('ERROR',error='(code 429): '+text)
 check(r.inspect('A')[0]['phase']=='ready','quota stop '+text)
event(pre)
stop('ERROR',error='HTTP 429 (rate_limited): too_many_requests')
check(r.inspect('A')==(None,''),'external rate limit ignored')
event(pre)
stop('ERROR',error='model quota exceeded')
t,_=r.inspect('A')
check(t['phase']=='ready','quota')
check('mock request' in r.checkpoint(t) and 'UNSHARED' not in r.checkpoint(t),'context filter')
event(pre)
current=['A']
s.get_current_keychain_token=lambda:current[0]
s.set_keychain_token=Mock(side_effect=lambda key:(current.__setitem__(0,key) or True,''))
s.notify=s.play_sound=s._sync_antigravity_onboarding_email=s._append_switch_log=Mock()
s._capture_antigravity_launch_args=lambda path:[]
s.snapshot_active_account=lambda **kwargs:None
s.refresh_token_payload_if_needed=lambda t:(t,False)
s._launch_antigravity_macos=Mock()
s._quit_antigravity_macos=Mock(side_effect=AssertionError('forced quit'))
s.auto_idle=Mock(return_value=False)
s.auto_quit=Mock(return_value=True)
def q(value):
 return {f+'_'+w:s.quota_data(w,(value if f=='claude' else 99)/100,None) for f in ('claude','gemini') for w in ('5h','weekly')}
data=dict(A=q(5),B=q(30),C=q(90),D=q(25))
s.fetch_active_usage_via_cli=lambda known_email:None
s.fetch_antigravity_usage=lambda token,**kw:data[token].copy()
def tick():
 buf=io.StringIO()
 with contextlib.redirect_stdout(buf):
  s.print_usage_json(auto=True)
 return json.loads(buf.getvalue())['auto_status']
fake=home/'agy'
fake.write_text("""#!/usr/bin/python3
import sys,json,os,pathlib
r=json.loads(sys.stdin.readline())
assert r['event']=='user'
p=pathlib.Path.cwd()/'invocations'
with p.open('a') as f:
 f.write(json.dumps([sys.argv,r])+'\\n')
print(json.dumps({'event':'result','result':{'conversation_id':'33333333-3333-3333-3333-333333333333','status':'SUCCESS','response':'mock successful'}}))
""")
fake.chmod(0o700)
s.find_agy_bin=lambda:str(fake)
event(pre,seed(cid2))
data['A']['gemini_5h']=s.quota_data('5h',0,None)
count=s.notify.call_count
check('多个任务' in tick() and not s.auto_quit.called,'hold multiple sessions')
check('多个任务' in tick() and s.notify.call_count==count+1,'single warning per hold')
stop('USER_CANCELED',seed(cid2))
check('保存' in tick() and not s.auto_quit.called,'prepare')
check(event(pre).get('terminationBehavior')=='terminate','safe pause')
stop('USER_CANCELED')
check(r.inspect('A')==(None,''),'cancel supersedes arm')
event(pre)
tick()
event(pre)
stop('TERMINAL_CUSTOM_HOOK')
check('等待任务停止写入' in tick() and s.auto_idle.call_args[0]==(12,),'confirmed stop idle check')
s.auto_idle.return_value=True
with patch.object(r.subprocess,'Popen') as worker:
 check('正在续跑' in tick() and current[0]=='C' and worker.call_count==1,'single dispatch')
 job=r.read(r.ROOT/'pending.json')
 check(not r.dispatch(job['task'],'C',job['context'],str(fake)),'duplicate blocked')
 check('正在续跑' in tick(),'worker holds switching')
with patch.object(r.time,'sleep'):
 r.worker()
check('mock successful' in (r.ROOT/'latest.txt').read_text(),'result file')
check(not (r.ROOT/'pending.json').exists(),'pending cleaned')
check(not r.inspect('C')[1],'worker released')
log=workspace/'invocations'
args,req=json.loads(log.read_text())
check('--no-server' in args and '--conversation' not in args and 'mock request' in req['message']['content'],'desktop fallback')
(r.CLI/'conversations').mkdir(parents=True)
(r.CLI/'conversations'/(cid+'.db')).touch()
r.run_cli(job)
args,req=json.loads(log.read_text().splitlines()[-1])
check(args[args.index('--conversation')+1]==cid and 'mock request' not in req['message']['content'],'exact resume')
check(s.set_keychain_token.call_count==1,'one switch')
# The target may turn out to be depleted once its full live quota is available.
(r.ACCOUNTS/'auto_switch_state.json').unlink()
event(pre)
stop('ERROR',error='quota exhausted')
data.update(A=q(91),B=q(5),C=q(0),D=q(15))
s.fetch_active_usage_via_cli=lambda known_email:q(0) if known_email=='A' else None
with patch.object(r,'dispatch') as dispatch:
 check('复核未通过' in tick() and current[0]=='A','low live balance after switch')
 check(not dispatch.called and not (r.ROOT/'pending.json').exists(),'no resubmission after failed check')
# Only a new, fully idle stop belongs in the automatic queue.
with r.ledger() as state:
 state['tasks'].clear()
 state.pop('history',None)
save(r.ACCOUNTS/'usage_cache.json',{'active_key':'A'})
event(pre)
stop('ERROR',error='Individual quota reached.')
recent=r.inspect('A')[0]
check(r.history_rows()[0]['status']=='recent','new stop')
stop('ERROR',error='Individual quota reached.')
check(r.inspect('A')[0]['ts']==recent['ts'],'duplicate stop does not extend window')
with patch.object(r.time,'time',return_value=recent['ts']+599):
 check(r.inspect('A')[0]['phase']=='ready','inside ten minutes')
with patch.object(r.time,'time',return_value=recent['ts']+600):
 check(r.inspect('A')==(None,''),'old stop leaves automatic queue')
 check(not r.dispatch(recent,'C','mock',str(fake)),'stale job cannot dispatch')
row=r.history_rows()[0]
check(row['status']=='pending' and row['canRun'],'historical pending')
check('变化' in r.manual_resume(s,cid,row['ts']+1),'wrong timestamp blocked')
check('额度' in r.manual_resume(s,cid,row['ts']),'must verify active quota')
s.fetch_active_usage_via_cli=lambda known_email:q(80)
with patch.object(r.subprocess,'Popen') as start:
 check('已启动' in r.manual_resume(s,cid,row['ts']) and start.call_count==1,'manual confirmation')
 check('有其他' in r.manual_resume(s,cid,row['ts']) and start.call_count==1,'no duplicate manual run')
job=r.read(r.ROOT/'pending.json')
r.finish(job,{'status':'SUCCESS'},'done')
check(r.history_rows()[0]['status']=='returned','record result')
event(pre)
stop('ERROR',error='Individual quota reached.')
event(pre,seed(cid2))
check(r.inspect('A')[0]['id']==cid2 and not r.history_rows()[0]['canRun'],'new work supersedes pause')
stop('USER_CANCELED',seed(cid2))
event(pre)
check(r.history_rows()[0]['status']=='updated','manual continuation invalidates previous stop')
stop('USER_CANCELED')
check(not r.history_rows()[0]['canRun'],'canceled task never replayed')
with patch.object(r.time,'time',return_value=time.time()+31*86400):
 check(r.history_rows()==[],'expire history')
subprocess.run(['/usr/bin/python3','-B',str(root/'setup_resume.py'),'--disable'],check=True)
check(not r.enabled() and list(r.read(r.BASE/'config/hooks.json'))==['existing'],'disable preserves unrelated hooks')
print(n,'resume checks passed')
