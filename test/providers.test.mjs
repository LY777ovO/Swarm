import test from 'node:test';
import assert from 'node:assert/strict';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {mkdirSync,mkdtempSync,rmSync,writeFileSync,readFileSync} from 'node:fs';
import {join} from 'node:path';
import {tmpdir} from 'node:os';

test('API worker, scoped changes, usage, dispatch wake-up and incremental Git import',async()=>{
 const dir=mkdtempSync(join(tmpdir(),'swarm-bridge-'));
 process.env.SWARM_HOME=dir;
 const {credentials,request,git}=await import('../lib/util.mjs');
 const {startHub}=await import('../lib/hub.mjs');
 const {runWorker}=await import('../lib/worker.mjs');
 const {apiTurn,apiStatus}=await import('../lib/api-worker.mjs');
 const {clientArgs}=await import('../lib/clients.mjs');
 assert.deepEqual(clientArgs('trae','request'),['exec','--sandbox','workspace-write','--ephemeral','-']);
 assert.equal(apiStatus('compatible',{SWARM_API_BASE:'http://example.org',SWARM_COMPATIBLE_MODEL:'demo',SWARM_API_KEY:'fake'}).authenticated,false);
 for(const provider of ['deepseek','openai']){
   assert.equal(apiStatus(provider,{}).authenticated,false);
   assert.equal(apiStatus(provider,{[provider.toUpperCase()+'_API_KEY']:'offline-test'}).authenticated,true);
 }
 const hub=startHub({port:'0',test:'yes'});
 await once(hub,'listening');
 const url='http://127.0.0.1:'+hub.address().port;
 const admin=(p,v)=>request(url,credentials().admin,p,v);
 let changes=[{path:'answer.js',content:'export const total = 2;'}];
 let received;
 const model=createServer(async(req,res)=>{
   const chunks=[];for await(const c of req)chunks.push(c);
   received=JSON.parse(Buffer.concat(chunks));
   assert.equal(req.url,'/v1/chat/completions');
   assert.equal(req.headers.authorization,'Bearer local-test');
   res.end(JSON.stringify({choices:[{message:{content:JSON.stringify({files:changes,summary:'Updated'})}}],usage:{prompt_tokens:16,completion_tokens:9,total_tokens:25}}));
 });
 model.listen(0,'127.0.0.1');await once(model,'listening');
 Object.assign(process.env,{SWARM_API_BASE:'http://127.0.0.1:'+model.address().port+'/v1',SWARM_COMPATIBLE_MODEL:'mock',SWARM_API_KEY:'local-test'});
 try{
  const cwd=join(dir,'repository');
  await admin('/api/roster',{action:'add',kind:'agents',id:'model',profile:'api-local',label:'local mock',driver:'compatible',device:'local'});
  const {key}=await admin('/api/worker-key',{id:'model'});
  const {id}=await admin('/api/swarm-create',{cwd,title:'Test',manager:'manager',thread:'00000000-0000-4000-8000-000000000001',requirement:'write JS',pool:{model:1}});
  await admin('/api/swarm-plan',{workspace:id,tasks:[{id:'api',title:'Answer',brief:'Create answer',scope:['answer.js']}]});
  await runWorker({id:'model',driver:'compatible',url,key,once:'yes'});
  const state=(await admin('/api/state')).swarmTasks.find(t=>t.id===id);
  assert.equal(state.tasks.api.status,'done');
  assert.equal(Object.values(state.runs)[0].usage.totalTokens,25);
  assert.deepEqual(JSON.parse(received.messages[1].content).files,[]);
  const merged=await admin('/api/integrate',{workspace:id});
  assert.match(git(join(dir,'repositories',id),'show',merged.commit+':answer.js'),/total = 2/);
  changes=[{path:'answer.js',content:'bad'},{path:'../escape.txt',content:'bad'}];
  writeFileSync(join(cwd,'answer.js'),'before');
  await assert.rejects(apiTurn('compatible',cwd,{scope:['answer.js'],brief:'test'}),/范围/);
  assert.equal(readFileSync(join(cwd,'answer.js'),'utf8'),'before');
  await admin('/api/primary-worker',{});
  const main=await admin('/api/worker-key',{id:'local-main'});
  const mixed=await admin('/api/swarm-create',{cwd,title:'Mixed',manager:'manager',thread:'00000000-0000-4000-8000-000000000003',requirement:'create two files',pool:{model:1,'local-main':1}});
  const fixture=join(dir,'fixture');
  mkdirSync(join(fixture,'ui'),{recursive:true});
  writeFileSync(join(fixture,'ui','ui.js'),'export const text = "hello";');
  changes=[{path:'data.js',content:'export const version = 7;'}];
  const plan=await admin('/api/swarm-plan',{workspace:mixed.id,tasks:[
    {id:'data',title:'Dataset',brief:'Write version',scope:['data.js']},
    {id:'ui',title:'Panel',brief:'Greeting',scope:['ui.js']}
  ]});
  assert.deepEqual(plan.tasks.map(t=>t.target),['model','local-main']);
  await Promise.all([
    runWorker({id:'model',driver:'compatible',url,key,once:'yes'}),
    runWorker({id:'local-main',driver:'test',url,key:main.key,once:'yes',fixture})
  ]);
  const result=await admin('/api/integrate',{workspace:mixed.id});
  assert.equal(result.review,true);
  assert.match(git(result.path,'show','HEAD:data.js'),/version = 7/);
  assert.match(git(result.path,'show','HEAD:ui.js'),/hello/);
  const parallel=await admin('/api/swarm-create',{cwd,title:'Wake',manager:'manager',thread:'00000000-0000-4000-8000-000000000002',requirement:'worker',pool:{'local-main':1},bindings:{'local-main':'a'.repeat(64)}});
  const identify=loginKey=>({worker:'local-main',machine:'test',kind:'test',workspaceProtocol:2,loginKey});
  const waiting=request(url,main.key,'/worker/claim',{...identify('b'.repeat(64)),wait:true});
  await assert.rejects(admin('/api/swarm-plan',{workspace:parallel.id,tasks:[{id:'leak',title:'Never',worker:'model',brief:'Not selected',scope:['ui.js']}]}),/API/);
  for(let i=0;i<100&&!((await admin('/api/state')).agents['local-main']);i++)await new Promise(r=>setTimeout(r,10));
  const start=performance.now();
  await admin('/api/swarm-plan',{workspace:parallel.id,tasks:[{id:'widget',title:'Widget',brief:'Create widget',scope:['ui.js'],effort:'high'}]});
  const rejected=await waiting;
  assert.ok(!rejected.job);assert.equal(rejected.waited,true);
  const reply=await request(url,main.key,'/worker/claim',identify('a'.repeat(64)));
  assert.equal(reply.job.expected,'a'.repeat(64));
  assert.equal(reply.job.task,'widget');
  assert.equal(reply.job.effort,'high');
  console.log('workspace switch test (ms)',Math.round(performance.now()-start));
 }finally{
  hub.close();model.close();hub.closeAllConnections();model.closeAllConnections();await once(hub,'close');
  rmSync(dir,{recursive:true,force:true});
 }
});

test('Windows installs are found without a terminal restart',async()=>{
 const dir=mkdtempSync(join(tmpdir(),'swarm-client-path-'));
 try{
   const {localClientCommand}=await import('../lib/clients.mjs');
   const env={LOCALAPPDATA:dir,USERPROFILE:dir,PATH:''};
   assert.equal(localClientCommand('claude',env,'win32'),null);
   const winget=join(dir,'Microsoft','WinGet','Links');
   mkdirSync(winget,{recursive:true});
   writeFileSync(join(winget,'claude.exe'),'fixture');
   assert.deepEqual(localClientCommand('claude',env,'win32'),{exe:join(winget,'claude.exe'),args:[]});
   const cursor=join(dir,'cursor-agent','versions','2026.12.23-045d656');
   const partial=join(dir,'cursor-agent','versions','2026.12.24-bbb');
   for(const folder of [cursor,partial]){
     mkdirSync(folder,{recursive:true});
     writeFileSync(join(folder,'node.exe'),'fixture');
   }
   writeFileSync(join(cursor,'index.js'),'fixture');
   assert.deepEqual(localClientCommand('cursor',env,'win32'),{exe:join(cursor,'node.exe'),args:[join(cursor,'index.js')]});
 }finally{rmSync(dir,{recursive:true,force:true});}
});

test('Claude browser recovery only opens official authorization URLs',async()=>{
 const {claudeAuthorizationUrl}=await import('../lib/clients.mjs');
 const official='https://claude.ai/oauth/authorize?state=fixture&code=true';
 assert.equal(claudeAuthorizationUrl('  '+official+'  '),official);
 assert.equal(claudeAuthorizationUrl('https://platform.claude.com/oauth/authorize?state=fixture'),
   'https://platform.claude.com/oauth/authorize?state=fixture');
 for(const url of ['http://claude.ai/oauth/authorize?state=fixture','https://claude.ai.example.org/oauth/authorize?state=fixture',
   'https://example.org@claude.ai/oauth/authorize?state=fixture','https://claude.ai/settings?state=fixture']){
   assert.equal(claudeAuthorizationUrl(url),null);
 }
});
