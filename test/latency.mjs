// Isolated scheduler benchmark. Never contacts a production hub or a model.
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {once} from 'node:events';
import assert from 'node:assert/strict';
const dir=mkdtempSync(join(tmpdir(),'swarm-timing-'));
process.env.SWARM_HOME=dir;
const {credentials,request,sleep}=await import('../lib/util.mjs');
const {startHub}=await import('../lib/hub.mjs');
const [cert,key]=process.argv.slice(2);
assert.equal(Boolean(cert),Boolean(key));
const hub=startHub({port:'0',test:'yes',cert,key});
await once(hub,'listening');
const url=(cert?'https':'http')+'://127.0.0.1:'+hub.address().port;
const admin=(p,v)=>request(url,credentials().admin,p,v);
try {
  await admin('/api/primary-worker',{});
  const main=await admin('/api/worker-key',{id:'local-main'});
  const {id}=await admin('/api/swarm-create',{cwd:join(dir,'repository'),title:'Wake',manager:'manager',thread:'00000000-0000-4000-8000-000000000002',requirement:'worker',pool:{'local-main':1}});
  const samples=[];
  const worker='local-main';
  for(let i=0;i<23;i++){
    const task='part'+i;
    const waiting=request(url,main.key,'/worker/claim',{worker,machine:'demo',kind:'test',workspaceProtocol:2,wait:true});
    await sleep(60);
    const start=performance.now();
    const plan=admin('/api/swarm-plan',{workspace:id,tasks:[{id:task,title:'Example',brief:'Create widget',scope:[task+'.js']}]});
    const reply=await waiting;
    const elapsed=performance.now()-start;
    await plan;
    assert.equal(reply.waited,true);
    assert.equal(reply.job.task,task);
    if(i>=3)samples.push(elapsed);
    await request(url,main.key,'/worker/finish',{worker,attempt:reply.job.id,detail:'End of scheduling measurement'});
  }
  samples.sort((a,b)=>a-b);
  console.log({transport:cert?'HTTPS':'HTTP',node:process.version,n:samples.length,p50_ms:samples[9].toFixed(2),p95_ms:samples[18].toFixed(2),max_ms:samples[19].toFixed(2)});
} finally {
  hub.close();hub.closeAllConnections();await once(hub,'close');
  rmSync(dir,{recursive:true,force:true});
}
