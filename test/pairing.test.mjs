import assert from 'node:assert/strict';
import {once} from 'node:events';
import {spawn} from 'node:child_process';
import {createServer} from 'node:http';
import {mkdirSync,mkdtempSync,rmSync,writeFileSync} from 'node:fs';
import {join} from 'node:path';
import {tmpdir} from 'node:os';
import {test} from 'node:test';

test('One Windows LAN invite joins multiple providers and an API worker returns a Git commit',
    {skip:process.platform!=='win32',timeout:45000},async(ctx)=>{
  const scratch=mkdtempSync(join(tmpdir(),'swarm-lan-code-'));
  process.env.SWARM_HOME=join(scratch,'host');
  const {startHub}=await import('../lib/hub.mjs');
  const {credentials,git,request}=await import('../lib/util.mjs');
  const {readPairingCode,redeemPairingCode}=await import('../lib/pairing.mjs');
  const server=startHub({port:'0',test:'yes','lan-port':'0'});
  await once(server,'listening');
  const url='http://127.0.0.1:'+server.address().port;
  const admin=(route,body)=>request(url,credentials().admin,route,body);
  let worker, api;
  try{
    const {code,maxJoins}=await admin('/api/lan-invite',{host:'127.0.0.1'});
    assert.equal(maxJoins,8);
    const decoded=readPairingCode(code);
    const wrongPin='SW1-'+Buffer.from(JSON.stringify([decoded.url.origin,'0'.repeat(64),decoded.invitation])).toString('base64url');
    await assert.rejects(redeemPairingCode(wrongPin,'Wrong peer'),/证书/);
    await assert.rejects(request(url,'','/pair/redeem',{name:'Cleartext',invitation:decoded.invitation}),/HTTPS/);
    const identity='a'.repeat(64);
    const [joined,claude,cursor]=await Promise.all([
      redeemPairingCode(code,'Independent worker','compatible'),
      redeemPairingCode(code,'Claude computer','claude',identity),
      redeemPairingCode(code,'Cursor computer','cursor'),
    ]);
    assert.equal(new Set([joined.id,claude.id,cursor.id]).size,3);
    assert.equal(new Set([joined.key,claude.key,cursor.key]).size,3);
    const state=await admin('/api/state');
    assert.equal(state.roster.devices[joined.id].label,'Independent worker');
    assert.equal(state.roster.agents[joined.id].driver,'compatible');
    assert.equal(state.roster.agents[cursor.id].driver,'cursor');
    const claims=await Promise.allSettled(Array.from({length:maxJoins-2},(_,i)=>redeemPairingCode(code,'Extra computer '+i)));
    assert.equal(claims.filter(result=>result.status==='fulfilled').length,maxJoins-3);
    assert.match(String(claims.find(result=>result.status==='rejected')?.reason),/名额已用完/);
    const pulse={worker:claude.id,machine:'Claude computer',authenticated:true,loginKey:identity};
    await assert.rejects(request(url,claude.key,'/worker/heartbeat',{...pulse,kind:'codex'}),/不一致/);
    await request(url,claude.key,'/worker/heartbeat',{...pulse,kind:'claude',loginKey:'b'.repeat(64)});
    assert.equal((await admin('/api/state')).agents[claude.id].healthy,false);
    await request(url,claude.key,'/worker/heartbeat',{...pulse,kind:'claude'});
    assert.equal((await admin('/api/state')).agents[claude.id].healthy,true);
    const repo=join(scratch,'repo');
    mkdirSync(repo);
    writeFileSync(join(repo,'answer.js'),'export const answer = 0;\n');
    git(repo,'init','-b','main');git(repo,'add','-A');git(repo,'commit','-m','Seed');
    const {id}=await admin('/api/swarm-create',{
      cwd:repo,title:'Pairing test',manager:'manager',thread:'00000000-0000-4000-8000-000000000001',
      requirement:'Change answer',pool:{[joined.id]:1},
    });
    await admin('/api/swarm-plan',{workspace:id,tasks:[{id:'feature',title:'Answer',brief:'Adjust answer',scope:['answer.js']}]});
    let modelCalls=0;
    api=createServer((req,res)=>{
      modelCalls++;
      assert.equal(req.headers.authorization,'Bearer worker-fixture');
      req.resume();
      res.end(JSON.stringify({choices:[{message:{content:JSON.stringify({files:[{path:'answer.js',content:'export const answer = 42;\n'}]})}}],
        usage:{prompt_tokens:12,completion_tokens:9,total_tokens:21}}));
    });
    api.listen(0,'127.0.0.1');await once(api,'listening');
    const pem=join(scratch,'host.pem');
    writeFileSync(pem,joined.cert);
    worker=spawn(process.execPath,[
      'cli.mjs','worker','--id',joined.id,'--url',joined.url,'--driver','compatible','--once','yes',
    ],{env:{...process.env,SWARM_HOME:join(scratch,'remote'),NODE_EXTRA_CA_CERTS:pem,SWARM_JOINED_WORKER_KEY:joined.key,
      SWARM_API_BASE:'http://127.0.0.1:'+api.address().port+'/v1',SWARM_API_KEY:'worker-fixture',SWARM_COMPATIBLE_MODEL:'fixture'},
      windowsHide:true,stdio:['ignore','pipe','pipe']});
    let log='';
    worker.stderr.on('data',b=>log+=b);
    worker.stdout.on('data',b=>log+=b);
    assert.equal((await once(worker,'exit'))[0],0,log);
    const group=(await admin('/api/state')).swarmTasks.find(row=>row.id===id);
    assert.equal(group.tasks.feature.status,'done',log);
    assert.equal(modelCalls,1);
    assert.equal(Object.values(group.runs)[0].usage.totalTokens,21);
    const merged=await admin('/api/integrate',{workspace:id});
    assert.equal(merged.review,true);
    assert.match(git(merged.path,'show','HEAD:answer.js'),/answer = 42/);
    const expiring=await admin('/api/lan-invite',{host:'127.0.0.1'});
    ctx.mock.timers.enable({apis:['Date'],now:expiring.expires});
    try{
      await assert.rejects(redeemPairingCode(expiring.code,'Too late'),/已过期/);
    }finally{
      ctx.mock.timers.reset();
    }
  }finally{
    if(worker&&worker.exitCode==null)worker.kill();
    if(api){api.close();api.closeAllConnections();}
    const closed=once(server,'close');
    server.close();server.closeAllConnections();
    await closed;
    // The LAN listener closes the SQLite handle in its close callback.
    for(let attempt=0;attempt<10;attempt++){
      try{rmSync(scratch,{recursive:true,force:true});break;}
      catch(error){if(attempt===9)throw error;await new Promise(resolve=>setTimeout(resolve,100));}
    }
  }
});
