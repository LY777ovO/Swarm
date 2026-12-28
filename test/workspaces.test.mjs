import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

test('new Swarm workspaces isolate repository snapshot and task identity', async () => {
  const scratch = mkdtempSync(join(tmpdir(), 'swarm-multi-'));
  process.env.SWARM_HOME = join(scratch, 'hub');
  const { createWorkspace, planWorkspace, workspaceRepo, publicWorkspaces } = await import('../lib/workspaces.mjs');
  const { openState, attach, claim } = await import('../lib/state.mjs');
  const { git } = await import('../lib/util.mjs');
  const db = openState(':memory:');
  const source = join(scratch, 'source');
  mkdirSync(source);
  try {
    git(source, 'init', '-b', 'main');
    writeFileSync(join(source, 'demo.txt'), 'source\n');
    git(source, 'add', '.');
    git(source, 'commit', '-m', 'Initial source');
    writeFileSync(join(source, 'demo.txt'), 'committed\n');
    git(source, 'commit', '-am', 'Change source');
    writeFileSync(join(source, 'demo.txt'), 'uncommitted\n');
    const thread = '00000000-0000-4000-8000-000000000001';
    const original = { thread, account: 'A', requirement: 'Legacy', base: 'base', tasks: [{ id: 'backend', brief: 'legacy' }] };
    db.mutate(state => attach(state, original));
    const first = db.mutate(state => createWorkspace(state, { thread, title: 'Actual task', requirement: 'Inspect committed file', manager: 'manager', cwd: source }));
    const second = db.mutate(state => createWorkspace(state, { thread, title: 'Independent task', requirement: 'Other work', manager: 'manager', cwd: source }));
    const repo = workspaceRepo(first.id);
    assert.equal(git(repo, 'rev-list', '--count', first.project.base), '1');
    assert.equal(git(repo, 'show', `${first.project.base}:demo.txt`), 'committed');
    db.mutate(state => planWorkspace(state, { workspace: first.id, tasks: [{ id: 'backend', title: 'Fix file', brief: 'Improve content', scope: ['demo.txt'], worker: 'local-b' }] }));
    const job = db.mutate(state => claim(state.collaborations[first.id], 'local-b', () => true, 'first')).job;
    assert.equal(job.start, first.project.base);
    assert.equal(db.read().tasks.backend.status, 'planned');
    assert.deepEqual(db.read().collaborations[second.id].tasks, {});
    assert.equal(publicWorkspaces(db.read()).length, 3);
    assert.equal(publicWorkspaces(db.read()).find(item => item.id === first.id).project.source, undefined);
  } finally {
    db.close();
    rmSync(scratch, { recursive: true, force: true });
  }
});

test('general teams support one local worker, mixed CLIs and multiple PCs without including API endpoints', async()=>{
 const {resolveTeam}=await import('../lib/workspaces.mjs');
 const host={id:'a',local:true,device:'local',ready:true,key:'a',driver:'codex'};
 const group=[host,{...host,id:'alias'}, {...host,id:'b',key:'b'}, {...host,id:'claude',driver:'claude',key:''},
   {...host,id:'api',key:'',driver:'deepseek'}, {...host,id:'x',driver:'compatible',key:''},
   ...['pc2','pc3','pc4'].map(id=>({...host,local:false,device:id,id,ready:id!=='pc4'}))];
 assert.deepEqual(resolveTeam('local-accounts',[host]),[host]);
 assert.deepEqual(resolveTeam('local-accounts',group).map(w=>w.id),['a','b','claude']);
 assert.deepEqual(resolveTeam('connected-computers',group).map(w=>w.id),['a','pc2','pc3']);
 assert.throws(()=>resolveTeam('connected-computers',[host]),/没有已连接/);
});
test('worker limit constrains actual simultaneous claims',async()=>{
 const {claim}=await import('../lib/state.mjs');
 for(const cap of [1,2,4,8]){
  const g={project:{base:'base',pool:{alpha:cap}},runs:{},events:[],tasks:{}};
  for(let i=0;i<=cap;i++)g.tasks['j'+i]={id:'j'+i,target:'alpha',status:'queued',title:'Task',history:[]};
  for(let i=0;i<cap;i++)assert.ok(claim(g,'alpha',()=>true,'r'+i).job);
  assert.equal(claim(g,'alpha',()=>true,'next').job,null);
 }
});
