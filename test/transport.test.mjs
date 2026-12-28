import assert from 'node:assert/strict';
import { once } from 'node:events';
import { execFileSync, spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';

test('HTTP pairing, scoped Git transfer, revision fencing and merged HTTP acceptance', async () => {
  const scratch = mkdtempSync(join(tmpdir(), 'swarm-http-'));
  process.env.SWARM_HOME = join(scratch, 'hub');
  const { credentials, git, request } = await import('../lib/util.mjs');
  const { startHub } = await import('../lib/hub.mjs');
  const server = startHub({ port: '0', test: 'yes' });
  await once(server, 'listening');
  const url = `http://127.0.0.1:${server.address().port}`;
  const keys = credentials();
  const manager = (path, data) => request(url, keys.admin, path, data);
  async function pull(worker, key, job) {
    const folder = join(scratch, worker);
    mkdirSync(folder, { recursive: true });
    git(folder, 'init', '-b', 'main');
    const payload = await request(url, key, `/worker/bundle/${job.id}`, undefined, { 'x-swarm-worker': worker });
    const bundle = join(scratch, `${job.id}.input`);
    writeFileSync(bundle, payload);
    git(folder, 'fetch', bundle, `refs/heads/swarm-export/${job.start}`);
    git(folder, 'switch', '--detach', job.start);
    return folder;
  }
  async function deliver(worker, key, job, folder) {
    git(folder, 'add', '.');
    git(folder, 'commit', '-m', 'Fixture change');
    const head = git(folder, 'rev-parse', 'HEAD');
    const name = `refs/heads/swarm-out/${job.id}`;
    git(folder, 'update-ref', name, head);
    const bundle = join(scratch, `${job.id}.out`);
    git(folder, 'bundle', 'create', bundle, name);
    return request(url, key, '/worker/finish', { worker, attempt: job.id, head, bundle: readFileSync(bundle, 'base64') });
  }
  const claim = async (worker, key) => (await request(url, key, '/worker/claim', { worker, account: worker, kind: 'test', machine: 'fixture', platform: 'fixture' })).job;
  const serverCode = `import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
const pages = [{index:0,status:'done',text:'page one'},{index:1,status:'failed'}];
createServer(async (req,res)=>{
 if(req.url==='/') return res.end(await readFile(new URL('./public/index.html',import.meta.url)));
 if(req.url==='/api/jobs/job/pages/1/retry') pages[1]={index:1,status:'done',text:'page two'};
 res.setHeader('Content-Type','application/json'); res.end(JSON.stringify({id:'job',pages}));
}).listen(Number(process.env.PORT),'127.0.0.1');
`;
  try {
    const { key } = await manager('/api/pair', { worker: 'fixture-2' });
    await assert.rejects(claim('fixture-2', keys.view), /not paired/);
    await manager('/api/attach', { thread: 'existing-thread', account: 'A' });
    await manager('/api/dispatch', { task: 'backend', worker: 'fixture-2' });
    await manager('/api/dispatch', { task: 'frontend', worker: 'local-b' });
    const blocked = await request(url, keys.local, '/worker/claim', { worker: 'local-b', kind: 'test', machine: 'fixture', limits: { rateLimits: { primary: { usedPercent: 100, resetsAt: Math.floor(Date.now() / 1000) + 60 } } } });
    assert.equal(blocked.job, null);
    assert.equal((await request(url, keys.local, '/worker/board', undefined, { 'x-swarm-worker': 'local-b' })).agents['local-b'].quotaBlocked, true);
    const backend = await claim('fixture-2', key);
    const frontend = await claim('local-b', keys.local);
    const backendDir = await pull('fixture-2', key, backend);
    const frontendDir = await pull('local-b', keys.local, frontend);
    await manager('/api/revise', { change: '单页重试', acceptance: 'retry', updates: [{ id: 'backend', brief: 'Add POST retry' }] });
    writeFileSync(join(backendDir, 'server.mjs'), `${serverCode}\n// initial checkpoint\n`);
    assert.equal((await deliver('fixture-2', key, backend, backendDir)).status, 'superseded');
    await assert.rejects(manager('/api/integrate', {}), /Wait for each/);
    const revised = await claim('fixture-2', key);
    assert.equal(revised.revision, 2);
    assert.notEqual(revised.start, backend.start);
    await pull('fixture-2', key, revised);
    writeFileSync(join(backendDir, 'server.mjs'), serverCode);
    writeFileSync(join(frontendDir, 'public', 'index.html'), '<button data-page-index="0" data-action="retry"></button><script>localStorage.getItem("job")</script>');
    assert.equal((await deliver('fixture-2', key, revised, backendDir)).status, 'done');
    assert.equal((await deliver('local-b', keys.local, frontend, frontendDir)).status, 'done');
    const report = await manager('/api/integrate', {});
    assert.equal(report.ok, true, report.log);
    assert.equal(report.cases.length, 3);
    const state = await manager('/api/state');
    assert.equal(state.integration.commit, report.commit);
    assert.equal(state.metrics.totalTokens, null);
    assert.ok(state.metrics.durationMs > 0);
    const created = await manager('/api/swarm-create', { thread: '00000000-0000-4000-8000-000000000001', title: 'Independent workspace', requirement: 'Change scoped backend file', manager: 'manager', cwd: join(scratch, 'hub', 'repository') });
    await manager('/api/swarm-plan', { workspace: created.id, tasks: [{ id: 'backend', title: 'Separate backend', scope: ['server.mjs'], brief: 'Write a separate change', worker: 'fixture-2' }] });
    assert.equal(await claim('fixture-2', key), null);
    const next = (await request(url, key, '/worker/claim', { worker: 'fixture-2', account: 'fixture-2', kind: 'test', machine: 'fixture', platform: 'fixture', workspaceProtocol: 2 })).job;
    assert.equal(next.workspace, created.id);
    await pull('fixture-2', key, next);
    writeFileSync(join(backendDir, 'server.mjs'), serverCode);
    assert.equal((await deliver('fixture-2', key, next, backendDir)).status, 'done');
    const second = await manager('/api/integrate', { workspace: created.id });
    await manager('/api/primary-worker', {});
    const primary = await manager('/api/worker-key', { id: 'local-main' });
    const parallel = await manager('/api/swarm-create', { thread: '00000000-0000-4000-8000-000000000002',
      title: 'Automatic assignment', requirement: 'Parallel work', manager: 'manager', cwd: join(scratch, 'hub', 'repository'), pool: { 'local-main': 2 } });
    const tasks = ['one', 'two', 'three'].map(id => ({ id, title: id, brief: 'Change ' + id, scope: [id + '.txt'] }));
    await manager('/api/swarm-plan', { workspace: parallel.id, tasks });
    await assert.rejects(manager('/api/dispatch', { workspace: parallel.id, task: 'one', worker: 'fixture-2' }), /执行账号/);
    const pick = async () => (await request(url, primary.key, '/worker/claim', { worker: 'local-main', machine: 'test', kind: 'test', workspaceProtocol: 2, parallel: true })).job;
    const firstJob = await pick();
    const secondJob = await pick();
    assert.notEqual(firstJob.task, secondJob.task);
    assert.equal(await pick(), null);
    await manager('/api/revise', { workspace: parallel.id, change: 'Update', updates: [{ id: 'one', brief: 'change again' }] });
    await request(url, primary.key, '/worker/finish', { worker: 'local-main', attempt: secondJob.id, detail: 'test' });
    assert.equal((await pick()).task, 'three');
    await request(url, primary.key, '/worker/finish', { worker: 'local-main', attempt: firstJob.id, detail: 'test' });
    assert.equal((await pick()).revision, 2);
    assert.equal(second.review, true, second.log);
    const separated = await manager('/api/state');
    assert.equal(separated.integration.commit, report.commit);
    assert.equal(separated.swarmTasks.find(item => item.id === created.id).integration.commit, second.commit);
    const transfer=await manager('/api/swarm-create',{thread:'00000000-0000-4000-8000-000000000003',
      title:'Reassign',requirement:'Keep work',manager:'manager',cwd:join(scratch,'hub','repository'),pool:{'fixture-2':1}});
    await manager('/api/swarm-plan',{workspace:transfer.id,tasks:[tasks[0]]});
    const queued=(await manager('/api/state')).swarmTasks.find(item=>item.id===transfer.id).tasks.one;
    const remove={action:'remove',kind:'devices',id:'fixture-2'};
    await assert.rejects(manager('/api/roster',remove),/排队/);
    await manager('/api/roster',{...remove,releaseQueued:[transfer.id+'/one/fixture-2/'+queued.queuedAt]});
    await assert.rejects(claim('fixture-2',key),/not paired/);
    const assign={workspace:transfer.id,task:'one',worker:'local-b',assignUnclaimed:true};
    await assert.rejects(manager('/api/dispatch',assign),/加入团队/);
    assert.equal((await manager('/api/dispatch',{...assign,addToTeam:true})).target,'local-b');
    await assert.rejects(manager('/api/dispatch',assign),/已分配/);
    assert.equal((await request(url,keys.local,'/worker/claim',{worker:'local-b',machine:'fixture',kind:'test',workspaceProtocol:2})).job.workspace,transfer.id);

    const apiKey = (await manager('/api/pair', { worker: 'fixture-api' })).key;
    const testKey = (await manager('/api/pair', { worker: 'fixture-tests' })).key;
    const launch = (worker, key, wait = false) => request(url, key, '/worker/claim', {
      worker, kind: 'test', machine: worker, workspaceProtocol: 2, wait,
    });
    const handoff = await manager('/api/swarm-create', {
      thread: '00000000-0000-4000-8000-000000000004', title: 'Interface handoff',
      requirement: 'Keep interface tests in sync', manager: 'manager', cwd: join(scratch, 'hub', 'repository'),
    });
    const workspace = handoff.id;
    await manager('/api/swarm-plan', { workspace, tasks: [
      { id: 'tests', title: 'Contract tests', brief: 'Verify the returned field', scope: ['contract-test.mjs'], worker: 'fixture-tests', dependsOn: ['api'] },
      { id: 'api', title: 'Interface', brief: 'Return userId', scope: ['contract.json'], worker: 'fixture-api' },
    ] });
    assert.equal((await launch('fixture-tests', testKey)).job, null);
    await assert.rejects(manager('/api/swarm-dependencies', { workspace, task: 'api', dependsOn: ['tests'] }), /循环/);
    await assert.rejects(manager('/api/swarm-dependencies', { workspace, task: 'tests', dependsOn: ['unknown'] }), /同一协作项目/);
    assert.equal((await manager('/api/swarm-dependencies', { workspace, task: 'tests', dependsOn: ['api'] })).revision, 1);
    const apiV1 = (await launch('fixture-api', apiKey)).job;
    const apiFolder = await pull('fixture-api', apiKey, apiV1);
    const field = 'contract.json';
    const checks = 'contract-test.mjs';
    const writeContract = name => writeFileSync(join(apiFolder, field), JSON.stringify({ field: name }));
    writeContract('userId');
    const waiting = launch('fixture-tests', testKey, true);
    await deliver('fixture-api', apiKey, apiV1, apiFolder);
    const apiHead1 = git(apiFolder, 'rev-parse', 'HEAD');
    const testV1 = (await waiting).job;
    assert.equal(testV1.start, apiHead1);
    assert.equal(testV1.dependencies[0].commit, apiHead1);
    const testFolder = await pull('fixture-tests', testKey, testV1);
    const writeCheck = name => writeFileSync(join(testFolder, checks),
      `import assert from 'node:assert/strict';\nimport {readFileSync} from 'node:fs';\nassert.equal(JSON.parse(readFileSync('contract.json','utf8')).field, '${name}');\n`);
    const runCheck = () => execFileSync(process.execPath, [checks], { cwd: testFolder, stdio: 'pipe' });
    writeCheck('userId');
    runCheck();
    await deliver('fixture-tests', testKey, testV1, testFolder);
    const oldTestHead = git(testFolder, 'rev-parse', 'HEAD');

    await manager('/api/revise', { workspace, change: 'Rename userId to accountId', updates: [{ id: 'api', brief: 'Return accountId' }] });
    const stateAfterChange = (await manager('/api/state')).swarmTasks.find(task => task.id === workspace);
    assert.equal(stateAfterChange.tasks.tests.brief, 'Verify the returned field');
    assert.equal(stateAfterChange.tasks.tests.revision, 2);
    assert.equal(stateAfterChange.tasks.tests.checkpoint, oldTestHead);
    assert.equal((await launch('fixture-tests', testKey)).job, null);
    const apiV2 = (await launch('fixture-api', apiKey)).job;
    await pull('fixture-api', apiKey, apiV2);
    writeContract('accountId');
    await deliver('fixture-api', apiKey, apiV2, apiFolder);
    const apiHead2 = git(apiFolder, 'rev-parse', 'HEAD');
    const testV2 = (await launch('fixture-tests', testKey)).job;
    assert.equal(testV2.task, testV1.task);
    assert.equal(testV2.workspace, testV1.workspace);
    assert.equal(testV2.dependencies[0].commit, apiHead2);
    assert.deepEqual(testV2.dependencies[0].files, [field]);
    assert.match(testV2.brief, new RegExp(apiHead2));
    await pull('fixture-tests', testKey, testV2);
    git(testFolder, 'merge-base', '--is-ancestor', apiHead2, testV2.start);
    git(testFolder, 'merge-base', '--is-ancestor', oldTestHead, testV2.start);
    assert.throws(runCheck, error => error.stderr.toString().includes('accountId'));
    writeCheck('accountId');
    runCheck();
    await deliver('fixture-tests', testKey, testV2, testFolder);
    const combined = await manager('/api/integrate', { workspace });
    assert.equal(combined.review, true, combined.log);
    execFileSync(process.execPath, [checks], { cwd: combined.path, stdio: 'pipe' });

    async function mcpCall(method, params) {
      const bridge = spawn(process.execPath, ['cli.mjs', 'mcp', '--url', url], { stdio: ['pipe', 'pipe', 'inherit'] });
      bridge.stdin.end(JSON.stringify({ jsonrpc: '2.0', id: 1, method, params }) + '\n');
      let output = '';
      for await (const chunk of bridge.stdout) output += chunk;
      return JSON.parse(output).result;
    }
    const discovered = await mcpCall('tools/list', {});
    assert.ok(discovered.tools.some(tool => tool.name === 'swarm_start'));
    const chat = {
      requestId: randomUUID(), thread: randomUUID(), title: 'Orders from Codex',
      cwd: join(scratch, 'hub', 'repository'), requirement: 'Filter orders',
      pool: { 'fixture-api': 1 },
      tasks: [{ id: 'filter', title: 'Filters', brief: 'Write filter settings', scope: ['contract.json'] }],
    };
    const callStart = arguments_ => mcpCall('tools/call', { name: 'swarm_start', arguments: arguments_ });
    const rejected = await callStart({ ...chat, tasks: [{ ...chat.tasks[0], scope: ['../outside'] }] });
    assert.equal(rejected.isError, true);
    const viaChat = JSON.parse((await callStart(chat)).content[0].text);
    assert.equal(viaChat.tasks[0].status, 'queued');
    const replay = JSON.parse((await callStart(chat)).content[0].text);
    assert.equal(replay.workspace, viaChat.workspace);
    assert.equal(replay.reused, true);
    const fromChat = (await launch('fixture-api', apiKey)).job;
    assert.equal(fromChat.workspace, viaChat.workspace);
    assert.equal(fromChat.task, 'filter');
    const chatState = (await manager('/api/state')).swarmTasks.find(task => task.id === viaChat.workspace);
    assert.equal(chatState.project.thread, chat.thread);
    assert.equal(chatState.project.origin, 'codex-chat');

    const localAccounts = [
      { id: 'local-main', label: 'Studio A', key: 'a'.repeat(64), ready: true },
      { id: 'local-b', label: 'Studio B', key: 'a'.repeat(64), ready: true },
    ];
    await manager('/api/chat-workers', { localAccounts });
    const twoAccounts = { ...chat, requestId: randomUUID(), team: 'two-local-codex',
      tasks: [...chat.tasks, { id: 'tests', title: 'Tests', brief: 'Check filters', scope: ['contract-test.mjs'] }] };
    delete twoAccounts.pool;
    assert.match((await callStart(twoAccounts)).content[0].text, /没有两个/);
    localAccounts[1].key = 'b'.repeat(64);
    await manager('/api/chat-workers', { localAccounts });
    const listed = JSON.parse((await mcpCall('tools/call', { name: 'swarm_workers', arguments: {} })).content[0].text).workers;
    assert.ok(listed.some(worker => worker.name === 'Studio B' && worker.ready));
    assert.ok(listed.every(worker => !Object.hasOwn(worker, 'key')));
    const locals = JSON.parse((await callStart(twoAccounts)).content[0].text);
    assert.deepEqual(locals.tasks.map(task => task.target), ['local-main', 'local-b']);
    assert.deepEqual(locals.selected.map(worker => worker.name), ['Studio A', 'Studio B']);
    const selected = (await manager('/api/state')).swarmTasks.find(task => task.id === locals.workspace);
    assert.equal(selected.project.bindings['local-b'], 'b'.repeat(64));

    const allPCs = JSON.parse((await callStart({...twoAccounts,requestId:randomUUID(),team:'connected-computers'})).content[0].text);
    assert.deepEqual(allPCs.selected.map(w=>w.id).sort(),['fixture-api','fixture-tests','local-main']);
    const allLocal = JSON.parse((await callStart({...twoAccounts,requestId:randomUUID(),team:'local-accounts'})).content[0].text);
    assert.deepEqual(allLocal.selected.map(w=>w.id),['local-main','local-b']);
    const twoPCs = { ...twoAccounts, requestId: randomUUID(), team: 'two-computers' };
    assert.match((await callStart(twoPCs)).content[0].text, /多台电脑在线/);
    await manager('/api/roster', { action: 'disable', kind: 'devices', id: 'fixture-tests' });
    const pcs = JSON.parse((await callStart(twoPCs)).content[0].text);
    assert.deepEqual(pcs.tasks.map(task => task.target), ['local-main', 'fixture-api']);
  } finally {
    server.closeAllConnections();
    await new Promise(resolve => server.close(resolve));
    rmSync(scratch, { recursive: true, force: true });
  }
});
