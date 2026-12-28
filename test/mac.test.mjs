import test from 'node:test';
import assert from 'node:assert/strict';
import {once} from 'node:events';
import {spawn} from 'node:child_process';
import {mkdtempSync,rmSync} from 'node:fs';
import {join} from 'node:path';
import {tmpdir} from 'node:os';
test('Mac shell: local resources and authenticated state in an empty profile',{timeout:15000},async()=>{
 const home=mkdtempSync(join(tmpdir(),'swarm mac '));
 const child=spawn(process.execPath,['mac/server.mjs'],{env:{...process.env,SWARM_HOME:home,SWARM_MAC_PORT:'0'},stdio:['ignore','pipe','inherit']});
 const ended=once(child,'exit');
 try{
  const url=new URL(await Promise.race([once(child.stdout,'data').then(([b])=>String(b).trim()),ended.then(()=>null)]));
  for(const path of ['/','/app.js','/style.css','/logo.svg']){
   const res=await fetch(url.origin+path);
   assert.equal(res.status,200);assert.ok((await res.text()).length>100);
  }
  const call=token=>fetch(url.origin+'/call',{method:'POST',headers:{Authorization:'Bearer '+token},body:JSON.stringify({op:'state'})});
  assert.equal((await call('missing')).status,401);
  const result=await call(url.hash.slice(1));assert.equal(result.status,200);assert.ok(Array.isArray(await result.json()));
 }finally{child.kill();await ended;rmSync(home,{recursive:true,force:true})}
});
