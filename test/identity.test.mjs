import test from 'node:test';
import assert from 'node:assert/strict';
import {profileFingerprint,selectWorkspace} from '../lib/manager.mjs';
import {setRoster} from '../lib/state.mjs';

test('Two workspaces under one email: restore only the redundant profile and verify the outcome',async()=>{
 const login=id=>({account:{email:'user@example.org',type:'chatgpt'},userId:'u',workspaceRouting:{chatgptAccountId:id}});
 const key=id=>profileFingerprint(login(id));
 const start=key('two'),target=key('one');
 let current='two',switches=0,ignore=false;
 const client={async rpc(method,input){
  if(method==='account/read')return login(current);
  if(method==='accountSession/list')return {sessions:[{sessionId:'s',isActive:true,selectedWorkspaceAccountId:current,workspaces:
   ['one','two','expired'].map(accountId=>({accountId,canAccessWithSession:accountId!=='expired'}))}]};
  assert.equal(method,'accountSession/switch');assert.deepEqual(input,{sessionId:'s',accountId:'one',allowBrowserLogin:false});
  switches++;if(!ignore)current=input.accountId;return {};
 }};
 assert.notEqual(start,target);
 assert.equal((await selectWorkspace(client,start,target,true)).length,2);
 await assert.rejects(selectWorkspace(client,start,key('expired')),/未授权/);
 await assert.rejects(selectWorkspace(client,target,target),/已变化/);
 assert.equal(switches,0);
 ignore=true;await assert.rejects(selectWorkspace(client,start,target),/未确认/);
 ignore=false;await selectWorkspace(client,start,target);
 assert.equal(current,'one');assert.equal(switches,2);
});
test('Each connector accepts multiple independent profiles, rejects duplicate slots',()=>{
 const state={keys:{},events:[]};
 for(const driver of ['claude','cursor','trae','agy','deepseek','openai','compatible','codex']){
   const add=(n,p)=>setRoster(state,{kind:'agents',label:driver,action:'add',driver,id:driver+n,device:'local',profile:driver+p},'key');
   add(1,1);add(2,2);assert.throws(()=>add(3,1),/已经添加/);
 }
});
