import test from 'node:test';
import assert from 'node:assert/strict';
import {join} from 'node:path';
import {mkdtempSync,writeFileSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {turnOptions} from '../lib/chat.mjs';
import {clientArgs,confirmedClient} from '../lib/clients.mjs';
import {Codex} from '../lib/codex.mjs';
import {setRoster,roster} from '../lib/state.mjs';
import {visibleMessage,visibleTurns,profileFingerprint} from '../lib/manager.mjs';
test('public chat progress shows commentary and safe activity summaries only',()=>{
 const turn={id:'t',status:'inProgress',items:[
  {type:'agentMessage',phase:'commentary',id:'m',text:'checking files'},
  {type:'reasoning',text:'private'},
  {type:'commandExecution',command:'pytest private',aggregatedOutput:'private'}]};
 const data=visibleTurns([turn]);
 assert.deepEqual(data.messages.map(m=>m.role),['update','activity']);
 assert.equal(data.activity,'运行测试');
 assert.ok(!JSON.stringify(data).includes('private'));
 assert.equal(visibleTurns([{...turn,status:'completed'}]).activity,'');
 assert.equal(visibleTurns([{...turn,status:'interrupted'}]).activity,'最近活动 · 运行测试');
 const denied=visibleTurns([{...turn,status:'failed',error:{codexErrorInfo:'usageLimitExceeded',message:'Usage limit reached'}}]);
 assert.equal(denied.failed,true);
 assert.match(denied.activity,/usageLimitExceeded.*Usage limit reached/);
});

test('same e-mail can use two distinct workspaces and no plain ids are stored',()=>{
 const a={userId:'alice',account:{type:'chatgpt',email:'x@example.org'},workspaceRouting:{chatgptAccountId:'a'}};
 const b={...a,workspaceRouting:{chatgptAccountId:'b'}};
 assert.match(profileFingerprint(a),/^[0-9a-f]{64}$/);
 assert.notEqual(profileFingerprint(a),profileFingerprint(b));
 assert.equal(profileFingerprint(a),profileFingerprint({...a,account:{...a.account,workspaceName:'renamed'}}));
 assert.equal(profileFingerprint({}),'');
});
test('app presence and ambiguous CLI status are not proof of authentication',()=>{
 for(const text of ['','CLI version 2','not signed in','{"loggedIn":false}','unauthenticated'])assert.equal(confirmedClient(text),false);
 for(const text of ['{"loggedIn":true}','Logged in as user','Authenticated'])assert.equal(confirmedClient(text),true);
});

test('attachments preserve image inputs and hide file metadata in history',()=>{
  const dir=mkdtempSync(join(tmpdir(),'swarm-input-'));
  try{
    const image=join(dir,'example.png'),doc=join(dir,'notes.md');
    writeFileSync(image,'image-fixture');writeFileSync(doc,'read only');
    const options=turnOptions({text:'现在读一下',files:[image,doc],effort:'high',fast:true});
    assert.equal(options.input[1].type,'localImage');
    assert.equal(options.input[1].path,image);
    assert.match(options.input[2].text,/read only/);
    assert.equal(visibleMessage({type:'userMessage',content:options.input}).text,'附件 × 2\n现在读一下');
    assert.throws(()=>turnOptions({text:'',files:[]}));
    assert.throws(()=>turnOptions({text:'ok',files:Array(7).fill(image)}));
    const old=visibleMessage({type:'userMessage',content:[{type:'text',text:'# Files mentioned by the user:\n## x.png\nImage attachment: true\n## My request:\n图片内容？'}]});
    assert.equal(old.text,'附件 × 1\n图片内容？');
  } finally {rmSync(dir,{recursive:true,force:true});}
});
test('turn request controls affect the RPC for new and resumed chats',async()=>{
  for (const previous of [undefined,'saved']){
    const calls=[];
    const c=Object.create(Codex.prototype);
    c.rpc=async(method,params)=>{
      calls.push({method,params});
      if(method==='turn/start')c.notify('turn/completed',{threadId:'id',turn:{status:'completed'}});
      return {thread:{id:'id'}};
    };
    await c.execute({previous,cwd:process.cwd(),model:'test',options:turnOptions({text:'hello',fast:true,effort:'high'}),onThread:()=>{},onNotify:()=>{},ask:()=>false});
    assert.equal(calls[0].method,previous?'thread/resume':'thread/start');
    const p=calls[1].params;
    assert.equal(p.model,'test');assert.equal(p.serviceTierForTurn,'priority');assert.equal(p.effort,'high');
    assert.equal(p.approvalPolicy,'on-request');assert.equal(p.sandboxPolicy.type,'workspaceWrite');
  }
});
test('command and file change approvals deny by default, allow only an explicit choice',async()=>{
  const c=Object.create(Codex.prototype);
  const responses=[];
  c.write=m=>responses.push(m.result.decision);
  for(const method of ['item/commandExecution/requestApproval','item/fileChange/requestApproval']){
    const json=JSON.stringify({method,id:5,params:{}});
    c.ask=null;c.receive(json);
    c.ask=()=>false;c.receive(json);
    c.ask=()=>true;c.receive(json);
    await new Promise(resolve=>setImmediate(resolve));
  }
  assert.deepEqual(responses,['decline','decline','accept','decline','decline','accept']);
});
test('three local client adapters separate text arguments and continued sessions',()=>{
  for(const id of ['agy','claude','cursor']){
    const args=clientArgs(id,'中英文 "a" & b','thread-2');
    assert.equal(args.at(-1),'中英文 "a" & b');
    assert.ok(args.includes('thread-2'));assert.ok(args.includes('json'));
    assert.ok(!args.includes('--force'));
    assert.throws(()=>clientArgs(id,'a','bad session'));
  }
});
test('remove only releases explicitly confirmed queued work, including hidden and legacy projects',()=>{
  const data={keys:{},runs:{},accounts:{},events:[],agents:{},tasks:{},project:{pool:{lab:1}}};
  setRoster(data,{action:'add',kind:'devices',id:'lab',label:'Laptop'},'test-key');
  const job={id:'test',title:'demo',target:'lab',status:'queued',queuedAt:'t0',checkpoint:'kept',history:['attempt']};
  data.tasks.test={...job};
  data.collaborations={other:{project:{pool:{lab:1,other:2}},events:[],tasks:{test:{...job},other:{...job,id:'other',target:'other'}}}};
  const remove=releaseQueued=>setRoster(data,{action:'remove',kind:'devices',id:'lab',releaseQueued});
  const accepted=['ocr-demo/test/lab/t0','other/test/lab/t0'];
  assert.throws(()=>remove(),/排队/);
  assert.throws(()=>remove([accepted[0]]),/排队/);
  data.collaborations.other.tasks.test.status='running';
  assert.throws(()=>remove(accepted),/执行/);
  assert.deepEqual(data.tasks.test,job);
  data.collaborations.other.tasks.test.status='queued';
  assert.throws(()=>remove([accepted[0],'other/test/lab/old']),/排队/);
  remove(accepted);
  for(const group of [data,data.collaborations.other]){
    assert.deepEqual(group.tasks.test,{...job,status:'planned',target:null,queuedAt:null});
    assert.equal(group.project.pool.lab,undefined);
  }
  assert.equal(data.collaborations.other.tasks.other.status,'queued');
  assert.equal(data.collaborations.other.project.pool.other,2);
  assert.equal(data.keys.lab,undefined);
});

test('removing device revokes paired agents and blocks removal during assigned jobs',()=>{
  const data={keys:{},runs:{},accounts:{},events:[],agents:{},tasks:{}};
  setRoster(data,{action:'add',kind:'devices',id:'lab',label:'Laptop'},'test-key');
  setRoster(data,{action:'add',kind:'agents',device:'lab',id:'dev',label:'Alice'},'key2');
  const remove=()=>setRoster(data,{action:'remove',kind:'devices',id:'lab'});
  data.collaborations={work:{runs:{r:{worker:'dev',status:'running'}}}};
  assert.throws(remove);
  assert.equal(data.keys.dev,'key2');
  data.collaborations.work.runs.r.status='done';
  remove();
  assert.equal(data.keys.dev,undefined);
  assert.equal(roster(data).devices.lab,undefined);
  assert.equal(roster(data).agents.dev,undefined);
  const eventCount=data.events.length;
  assert.deepEqual(remove(),{removed:[],alreadyRemoved:true});
  assert.equal(data.events.length,eventCount);
  assert.deepEqual(setRoster(data,{action:'remove',kind:'agents',id:'dev'}),{removed:[],alreadyRemoved:true});
  assert.throws(()=>setRoster(data,{action:'remove',kind:'devices',id:'!'}));
  assert.throws(()=>setRoster(data,{action:'remove',kind:'devices',id:'local'}));
});
