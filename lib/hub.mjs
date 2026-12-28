import { createServer } from 'node:http';
import { createServer as secureServer } from 'node:https';
import { randomUUID } from 'node:crypto';
import { existsSync, readFileSync, mkdirSync, writeFileSync, statSync } from 'node:fs';
import { join, resolve } from 'node:path';
import {once} from 'node:events';
import { addDependencies, attach, board, claim, event, now, openState, queue, revise, roster, setRoster, settle, waitingForDependencies, workerDrivers } from './state.mjs';
import { check, credentials, git, home, root, same, save, sha, slug, token } from './util.mjs';
import {lanAddresses,makePairingCode,managedLanTls,privateIpv4} from './pairing.mjs';
import { initial, seedRepository, taskPlan } from '../demo/sample.mjs';
import { verify } from '../demo/verify.mjs';
import { chatWorkers, createWorkspace, groups, legacy, locateRun, planWorkspace, publicWorkspaces, startFromChat, workspace, workspaceRepo } from './workspaces.mjs';

const sessionTimeout = 90_000;
const maxBundle = 12 * 1024 * 1024;
const inviteLifetime = 5 * 60 * 1000;
const inviteCapacity = 8;
const assets = { '/': ['index.html', 'text/html'], '/style.css': ['style.css', 'text/css'], '/board.js': ['board.js', 'text/javascript'] };
const json = (res, value, code = 200) => res.writeHead(code, { 'Content-Type': 'application/json; charset=utf-8' }).end(JSON.stringify(value));

async function body(req, maxSize=maxBundle * 1.4 + 10_000) {
  const chunks = [];
  let size = 0;
  for await (const chunk of req) {
    size += chunk.length;
    check(size <= maxSize, 'Request too large', 413);
    chunks.push(chunk);
  }
  try { return JSON.parse(Buffer.concat(chunks).toString('utf8') || '{}'); }
  catch { throw Object.assign(new Error('Invalid JSON'), { status: 400 }); }
}

export function normalizeLimits(value) {
  const entry = value?.rateLimitsByLimitId?.codex || value?.rateLimits;
  const limits = [entry?.primary, entry?.secondary].filter(item => Number.isFinite(item?.usedPercent));
  return limits.map(item => ({ used: Math.min(100, Math.max(0, item.usedPercent)), minutes: item.windowDurationMins ?? null, resetsAt: item.resetsAt ?? null }));
}

function safeUsage(value, kind) {
  const numbers = {};
  if (!value || !['codex','deepseek','openai','compatible'].includes(kind)) return null;
  for (const key of ['inputTokens', 'cachedInputTokens', 'outputTokens', 'reasoningOutputTokens', 'totalTokens']) {
    if (Number.isSafeInteger(value[key]) && value[key] >= 0) numbers[key] = value[key];
  }
  return Object.keys(numbers).length ? numbers : null;
}

function clean(value, limit = 240) {
  return String(value || '').replace(/[\x00-\x1f\x7f]/g, ' ').slice(0, limit);
}

function prepareHandoff(repo, group, task, start) {
  const previous = group.runs[task.history.at(-1)]?.dependencies || [];
  const dependencies = [];
  for (const id of task.dependsOn) {
    const upstream = group.tasks[id];
    const head = upstream.head;
    try {
      const common = git(repo, 'merge-base', start, head);
      if (common === start) start = head;
      else if (common !== head) {
        const tree = git(repo, 'merge-tree', '--write-tree', '--no-messages', start, head);
        start = git(repo, 'commit-tree', tree, '-p', start, '-p', head, '-m', `MergeBees handoff: ${id} to ${task.id}`);
      }
      const lastHead = previous.find(item => item.task === id)?.commit;
      const run = group.runs[upstream.history.at(-1)];
      const before = lastHead || run?.start || group.project.base;
      const diff = git(repo, 'diff', '--name-only', '--no-renames', before, head, '--');
      dependencies.push({ task: id, title: upstream.title, revision: upstream.revision, commit: head,
        files: diff ? diff.split('\n').slice(0, 24) : [] });
    } catch (error) {
      console.warn('MergeBees handoff:', error.message);
      throw new Error(`无法把「${upstream.title || id}」的提交交给「${task.title}」。请检查两项任务间的 Git 冲突，解决后重新派发。`);
    }
  }
  return { start, dependencies, summary: [
    '上游 Git 交接。下面的提交已进入本轮工作区。请按当前代码或接口规范更新本任务，只修改分给你的文件。',
    ...dependencies.map(item => [
      `- ${item.title || item.task}（第 ${item.revision} 版，提交 ${item.commit}）`,
      item.files.length ? `变更文件：${item.files.join('、')}` : '从上次交付到现在没有新增文件变化。',
    ].join(' ')),
  ].join('\n') };
}

export function startHub(options = {}) {
  const access = credentials();
  const repo = join(home, 'repository');
  const exportsDir = join(home, 'bundles');
  const base = seedRepository(repo);
  mkdirSync(exportsDir, { recursive: true });
  const state = openState(join(home, 'swarm.sqlite'));
  const integrating = new Set();
  const localChatAccounts = new Map();
  function chatDirectory(data) {
    let names = {};
    try { names = JSON.parse(readFileSync(join(home, 'display-names.json'), 'utf8')) || {}; }
    catch { /* Display aliases are optional. */ }
    return chatWorkers(data, localChatAccounts, names);
  }
  const invitations=new Map();
  const lanConfig=join(home,'lan-host.json');
  const lanPort=options.test==='yes'&&options['lan-port']==='0'?0:4382;
  let lan=null, managedServer=null, opening=null;
  const legacyCert=options.cert&&options.key?readFileSync(resolve(options.cert)):null;

  async function enableLan(host) {
    if(lan)return lan;
    if(opening)return opening;
    const valid=lanAddresses().includes(host)||(options.test==='yes'&&host==='127.0.0.1');
    check(valid,'请选择这台电脑上当前有效的私网地址');
    opening=(async()=>{
      const tls=await managedLanTls(join(home,'tls'),host);
      const listener=secureServer(tls.options,wrapped);
      listener.listen(lanPort,host);
      await once(listener,'listening');
      listener.on('error',error=>console.error('MergeBees LAN listener:',error.message));
      managedServer=listener;
      lan={url:'https://'+host+':'+listener.address().port,cert:tls.cert};
      if(lanPort)save(lanConfig,{host});
      return lan;
    })();
    try{return await opening;}finally{opening=null;}
  }
  // At most one pending claim per worker. No transaction is held while idle.
  const waiting = new Map();
  function wakeWorkers(rosterChanged) {
    if(!waiting.size)return;
    if(rosterChanged) {
      for (const wake of [...waiting.values()]) wake(true);
      return;
    }
    for(const [,group] of groups(state.read())) {
      for(const task of Object.values(group.tasks)) {
        if(task.status==='queued'&&!waitingForDependencies(group,task).length) waiting.get(task.target)?.(true);
      }
    }
  }
  function waitForDispatch(worker,res) {
    return new Promise(resolve=>{
      waiting.get(worker)?.(false);
      const wake=ready=>{
        clearTimeout(timer); res.off('close',closed);
        if(waiting.get(worker)===wake)waiting.delete(worker);
        resolve(ready);
      };
      const closed=()=>wake(false);
      const timer=setTimeout(closed,9000);
      waiting.set(worker,wake);res.once('close',closed);
    });
  }

  function requireWorker(key, worker) {
    check(typeof worker === 'string' && slug.test(worker), 'Invalid worker ID');
    const expected = worker === 'local-b' ? access.local : state.read().keys[worker];
    check(same(key, expected), 'Worker is not paired', 401);
  }

  function active(state, id, worker) {
    const match = locateRun(state, id);
    check(match?.run.worker === worker && match.run.status === 'running', 'Attempt is no longer active', 409);
    return match;
  }

  function makeBundle(commit, repo) {
    check(sha.test(commit), 'Invalid commit');
    const path = join(exportsDir, `${commit}.bundle`);
    if (!existsSync(path)) {
      const ref = `refs/heads/swarm-export/${commit}`;
      git(repo, 'update-ref', ref, commit);
      git(repo, 'bundle', 'create', path, ref);
    }
    check(statSync(path).size <= maxBundle, 'Workspace exceeds prototype bundle limit', 413);
    return readFileSync(path);
  }

  function importBundle(run, task, input, repo) {
    check(sha.test(input.head || '') && typeof input.bundle === 'string' && input.bundle.length <= maxBundle * 1.34, 'Invalid Git bundle');
    const path = join(exportsDir, `${run.id}.incoming`);
    writeFileSync(path, Buffer.from(input.bundle, 'base64'));
    const ref = `refs/heads/swarm-out/${run.id}`;
    git(repo, 'fetch', '--no-tags', '--no-write-fetch-head', path, `${ref}:refs/swarm/received/${run.id}`);
    const head = git(repo, 'rev-parse', `refs/swarm/received/${run.id}`);
    check(head === input.head && head !== run.start, 'Published commit does not match the reported change');
    git(repo, 'merge-base', '--is-ancestor', run.start, head);
    const files = git(repo, 'diff', '--name-only', '--no-renames', run.start, head).split('\n');
    check(files.every(file => task.scope.some(path => path.endsWith('/') ? file.startsWith(path) : file === path)), 'Commit changed files outside the assigned scope');
    return head;
  }

  async function integrate(id = legacy) {
    check(!integrating.has(id), 'Integration already runs', 409);
    const snap = workspace(state.read(), id);
    check(snap.project && Object.keys(snap.tasks).length > 0 && Object.values(snap.tasks).every(task => task.status === 'done' && task.head), 'Wait for each current task to deliver a commit', 409);
    const repo = workspaceRepo(id);
    integrating.add(id);
    const startedAt = now();
    const path = join(home, 'integrations', randomUUID());
    const refs = Object.fromEntries(Object.values(snap.tasks).map(task => [task.id, task.head]));
    let result;
    try {
      mkdirSync(join(home, 'integrations'), { recursive: true });
      git(repo, 'worktree', 'add', '--detach', path, snap.project.base);
      for (const head of Object.values(refs)) git(path, 'merge', '--no-ff', '--no-edit', head);
      const commit = git(path, 'rev-parse', 'HEAD');
      if (id === legacy) result = { ...await verify(path, snap.project.acceptance), commit, path };
      else {
        git(path, 'diff', '--check', snap.project.base, commit);
        git(repo, 'update-ref', 'refs/heads/swarm/review', commit);
        result = { ok: false, review: true, cases: ['Git 差异检查通过'], log: '已合并，等待业务验收。', commit, path };
      }
    } catch (error) {
      result = { ok: false, cases: [], log: error.message, path };
    } finally {
      integrating.delete(id);
    }
    return state.mutate(data => {
      const current = workspace(data, id);
      const stale = snap.project.revision !== current.project.revision || Object.entries(refs).some(([id, commit]) => current.tasks[id].head !== commit);
      const record = { ...result, refs, startedAt, finishedAt: now(), revision: snap.project.revision, stale };
      if (result.ok && !stale) git(repo, 'update-ref', 'refs/heads/swarm/accepted', result.commit);
      current.integration = record;
      event(current, stale ? '验收结果已过期' : result.ok ? '集成验收通过' : result.review ? '已合并，等待验收' : '集成验收失败', result.commit || result.log.slice(0, 180));
      return record;
    });
  }

  async function handle(req, res) {
    res.setHeader('Cache-Control', 'no-store');
    res.setHeader('X-Content-Type-Options', 'nosniff');
    res.setHeader('Content-Security-Policy', "default-src 'self'; object-src 'none'; frame-ancestors 'none'");
    const { pathname } = new URL(req.url, 'http://swarm.local');
    const loopback=['127.0.0.1','::1','::ffff:127.0.0.1'].includes(req.socket.remoteAddress);
    if (req.method === 'GET' && assets[pathname]) {
      const [file, type] = assets[pathname];
      return res.writeHead(200, { 'Content-Type': `${type}; charset=utf-8` }).end(readFileSync(join(root, 'public', file)));
    }
    if(req.method==='POST' && ['/api/dispatch','/api/swarm-start','/api/swarm-plan','/api/swarm-dependencies','/api/revise','/api/roster','/worker/finish'].includes(pathname)){
      res.once('finish',()=>{ if(res.statusCode===200)wakeWorkers(pathname==='/api/roster'); });
    }
    const key = req.headers.authorization?.match(/^Bearer ([a-f0-9]+)$/)?.[1];
    if(pathname==='/pair/redeem'){
      check(req.method==='POST'&&req.socket.encrypted,'请通过主机的 HTTPS 地址配对',403);
      const input=await body(req,1500);
      const ticket=typeof input?.invitation==='string'?invitations.get(input.invitation):null;
      check(ticket&&Date.now()<ticket.expires,'连接码已过期或名额已用完，请让主机生成新码',401);
      const label=clean(input.name,60).trim();
      check(label,'请填写执行端名称');
      const id='pc-'+randomUUID();
      const workerKey=token();
      state.mutate(data=>setRoster(data,{action:'add',kind:'devices',id,label,driver:input.driver||'codex',joined:true,loginKey:input.loginKey},workerKey));
      if(--ticket.remaining===0)invitations.delete(input.invitation);
      return json(res,{id,key:workerKey});
    }
    if (req.method === 'GET' && pathname === '/api/state') {
      const localBoard = loopback && /^127\.0\.0\.1:\d+$/.test(req.headers.host || '');
      check(localBoard || same(key, access.admin) || same(key, access.view), 'Board access key required', 401);
      const snapshot = state.read();
      return json(res, { ...board(snapshot), swarmTasks: publicWorkspaces(snapshot) });
    }
    check(['POST', 'GET'].includes(req.method), 'Method not allowed', 405);
    if (pathname.startsWith('/worker/')) {
      const input = req.method === 'POST' ? await body(req) : {};
      const worker = input.worker || req.headers['x-swarm-worker'];
      requireWorker(key, worker);
      if (pathname === '/worker/board' && req.method === 'GET') {
        const snapshot = state.read();
        return json(res, { ...board(snapshot), swarmTasks: publicWorkspaces(snapshot) });
      }
      if (pathname.startsWith('/worker/bundle/') && req.method === 'GET') {
        const { run, id } = active(state.read(), pathname.split('/').at(-1), worker);
        return res.writeHead(200, { 'Content-Type': 'application/octet-stream' }).end(makeBundle(run.start, workspaceRepo(id)));
      }
      check(req.method === 'POST', 'Method not allowed', 405);
      if (pathname === '/worker/heartbeat' || pathname === '/worker/claim') {
        const take=()=>state.mutate(data => {
          const old = data.agents[worker];
          const kind = workerDrivers.includes(input.kind) ? input.kind : 'test';
          if (kind!=='test') check((roster(data).agents[worker]?.driver || 'codex')===kind, '执行端类型与连接不一致');
          const label = clean(input.account, 70) || worker;
          const expectedIdentity=data.workerBindings?.[worker];
          const matchesIdentity=!expectedIdentity||same(input.loginKey,expectedIdentity);
          const healthy = input.authenticated===true&&matchesIdentity || (kind==='test'&&options.test==='yes');
          const limits = normalizeLimits(input.limits);
          const quotaBlocked = limits.some(limit => limit.used >= 100 && (!limit.resetsAt || limit.resetsAt * 1000 > Date.now()));
          const machine = clean(input.machine, 100);
          check(machine, 'Worker hostname required');
          if (kind === 'test') check(options.test === 'yes', 'Test workers disabled', 403);
          data.agents[worker] = { id: worker, machine, ip: clean(req.socket.remoteAddress), account: label, kind, healthy,
            quotaBlocked, lastAt: now(), platform: clean(input.platform, 50), error: matchesIdentity?clean(input.error):'执行端登录已切换' };
          data.accounts[worker] = { label, source: kind === 'codex' ? 'Codex App Server' : kind, limits, at: now(), authenticated: healthy };
          if (!old) event(data, '执行端已连接', `${machine} / ${label}`, { worker });
          const workspaces = groups(data);
          let activeWorkspace;
          for (const [, group] of workspaces) {
            for (const run of Object.values(group.runs)) {
              if (run.worker !== worker || run.status !== 'running') continue;
              if (Date.now() - Date.parse(run.lastAt) >= sessionTimeout) settle(group, run, { detail: '执行端心跳中断，等待重新派发' });
              else activeWorkspace = group;
            }
          }
          const directory = roster(data);
          const slot = directory.agents[worker];
          const canReceive = slot?.enabled && directory.devices[slot.device]?.enabled;
          if (pathname === '/worker/claim' && healthy && !quotaBlocked && canReceive) {
            for (const [id, group] of workspaces) {
              if (activeWorkspace && activeWorkspace !== group) continue;
              if (activeWorkspace && !input.parallel) continue;
              if (id !== legacy && input.workspaceProtocol !== 2) continue;
              const expected=group.project?.bindings?.[worker]||data.workerBindings?.[worker];
              if(expected && expected!==input.loginKey)continue;
              const { job } = claim(group, worker, () => true, randomUUID(), data.agents[worker],
                (task, start) => prepareHandoff(workspaceRepo(id), group, task, start));
              if (job) return { job: { ...job, workspace: id, expected } };
            }
          }
          return { job: null };
        });
        let result=take();
        if(!result.job && pathname==='/worker/claim' && input.wait===true && !res.destroyed){
          const ready=await waitForDispatch(worker,res);
          if(res.destroyed)return;
          if(ready){ requireWorker(key,worker); result=take(); }
          result.waited=true;
        }
        return json(res,result);
      }
      if (pathname === '/worker/report') {
        return json(res, state.mutate(data => {
          const { group, run } = active(data, input.attempt, worker);
          run.lastAt = now();
          if (data.agents[worker]) data.agents[worker].lastAt = run.lastAt;
          if (input.activity) run.activity = clean(input.activity);
          if (input.model) run.model = clean(input.model, 80);
          if (input.effort) run.effort = clean(input.effort, 24);
          if (input.thread) run.thread = clean(input.thread, 100);
          const usage = safeUsage(input.usage, data.agents[worker]?.kind);
          if (usage) run.usage = usage;
          if (Array.isArray(input.messages) && ['codex','claude','cursor','agy','trae','deepseek','openai','compatible'].includes(data.agents[worker]?.kind)) {
            run.messages = input.messages.filter(item => typeof item?.id === 'string' && ['assistant', 'user'].includes(item.role) && typeof item.text === 'string')
              .slice(-15).map(item => ({ id: clean(item.id, 120), role: item.role, text: item.text.slice(0, 4000) }));
          }
          return { outdated: group.tasks[run.task].revision !== run.revision };
        }));
      }
      if (pathname === '/worker/finish') {
        const snap = state.read();
        const previous = locateRun(snap, input.attempt)?.run;
        if (previous?.worker === worker && previous.status !== 'running') return json(res, { status: previous.status });
        const { id, group, run } = active(snap, input.attempt, worker);
        const head = input.bundle ? importBundle(run, group.tasks[run.task], input, workspaceRepo(id)) : null;
        return json(res, state.mutate(data => {
          const current = active(data, input.attempt, worker);
          return settle(current.group, current.run, { head, detail: clean(input.detail) });
        }));
      }
      return json(res, { error: 'Unknown worker route' }, 404);
    }
    check(same(key, access.admin), 'Manager access key required', 401);
    check(req.method === 'POST', 'Method not allowed', 405);
    const input = await body(req);
    if(pathname==='/api/lan-info'||pathname==='/api/lan-invite'){
      check(loopback,'请在主机上生成连接码',403);
      if(pathname==='/api/lan-info')return json(res,{addresses:lanAddresses(),url:lan?.url||''});
      const endpoint=await enableLan(input.host);
      check(privateIpv4(new URL(endpoint.url).hostname),'当前监听地址不支持私网配对');
      for(const [code,ticket] of invitations)if(Date.now()>=ticket.expires)invitations.delete(code);
      check(invitations.size<24,'有效邀请太多，请等旧码过期再生成',429);
      const secret=token(), expires=Date.now()+inviteLifetime;
      const code=makePairingCode(endpoint.url,endpoint.cert,secret);
      invitations.set(secret,{expires,remaining:inviteCapacity});
      return json(res,{code,url:endpoint.url,expires,maxJoins:inviteCapacity});
    }
    if (pathname === '/api/primary-worker') return json(res, state.mutate(data => {
      data.keys['local-main'] ||= token();
      return { ready: true };
    }));
    if (pathname === '/api/attach') return json(res, state.mutate(data => attach(data, { thread: input.thread, account: input.account, requirement: input.requirement || initial, base, tasks: taskPlan })));
    if (pathname === '/api/swarm-create') return json(res, state.mutate(data => createWorkspace(data, input)));
    if (pathname === '/api/swarm-start') {
      check(loopback, '请从主机上的 Codex 对话派工', 403);
      return json(res, state.mutate(data => startFromChat(data, input, chatDirectory(data))));
    }
    if (pathname === '/api/chat-workers') {
      check(loopback, '请在主机查看可用执行端', 403);
      const data = state.read();
      if (Array.isArray(input.localAccounts)) {
        const { agents } = roster(data);
        localChatAccounts.clear();
        for (const account of input.localAccounts) {
          const id = account?.id;
          const slot = agents[id];
          if (id !== 'local-main' && slot?.device !== 'local') continue;
          if (slot?.driver && slot.driver !== 'codex') {
            if (!slot.enabled || !account.external) continue;
            localChatAccounts.set(id, {label: clean(account.label, 75), key:'', ready: account.ready === true, at: Date.now()});
            continue;
          }
          if (typeof account.key !== 'string' || !/^[a-f0-9]{64}$/.test(account.key)) continue;
          localChatAccounts.set(id, { label: clean(account.label, 75), key: account.key, ready: account.ready === true, at: Date.now() });
        }
      }
      return json(res, { workers: chatDirectory(data).map(({ key, ...worker }) => worker) });
    }
    if (pathname === '/api/swarm-brief') return json(res, state.mutate(data => {
      const group = workspace(data, input.workspace);
      check(group.project && typeof input.workspace === 'string' && input.workspace !== legacy, '请选择新建的 MergeBees 任务');
      if (!group.project.managerQueuedAt) {
        group.project.managerQueuedAt = now();
        event(group, '负责人消息已入队', '等待绑定的会话启动分工。');
      }
      return { managerQueuedAt: group.project.managerQueuedAt };
    }));
    if (pathname === '/api/swarm-plan') return json(res, state.mutate(data => planWorkspace(data, input)));
    if (pathname === '/api/swarm-dependencies') return json(res, state.mutate(data => {
      check(typeof input.workspace === 'string' && input.workspace !== legacy, '请选择 MergeBees 协作项目');
      return addDependencies(workspace(data, input.workspace), input.task, input.dependsOn);
    }));
    if (pathname === '/api/dispatch') return json(res, state.mutate(data => {
      const group = workspace(data, input.workspace);
      const directory = roster(data);
      if (input.assignUnclaimed === true) {
        check(group.tasks[input.task]?.status === 'planned' && !group.tasks[input.task].target, '此任务已分配，请刷新', 409);
        check(Object.hasOwn(directory.agents, input.worker), '执行账号已移除', 409);
        if (group.project?.pool && !Object.hasOwn(group.project.pool, input.worker)) {
          check(input.addToTeam === true, '请确认将新账号加入团队');
          group.project.pool[input.worker] = 1;
        }
      }
      return queue(group, input.task, input.worker, directory);
    }));
    if (pathname === '/api/roster') return json(res, state.mutate(data => setRoster(data, input, token())));
    if (pathname === '/api/transcript') {
      const run = locateRun(state.read(), input.attempt)?.run;
      check(run, '这个执行记录还没有会话', 404);
      return json(res, { thread: run.thread, messages: run.messages || [] });
    }
    if (pathname === '/api/worker-key') {
      const data = state.read();
      const id = input.id;
      check(typeof id === 'string' && slug.test(id) && Object.hasOwn(roster(data).agents, id), '找不到执行端', 404);
      const key = id === 'local-b' ? access.local : data.keys[id];
      check(key, '执行端尚未配对', 404);
      return json(res, { key });
    }
    if (pathname === '/api/revise') return json(res, state.mutate(data => revise(workspace(data, input.workspace), input)));
    if (pathname === '/api/integrate') return json(res, await integrate(input.workspace));
    if (pathname === '/api/account') return json(res, state.mutate(data => {
      data.accounts.manager = { label: data.project?.account || '原对话', source: '当前 Codex 对话', limits: normalizeLimits(input), at: now(), authenticated: true };
      return data.accounts.manager;
    }));
    if (pathname === '/api/pair') return json(res, state.mutate(data => {
      check(typeof input.worker === 'string' && slug.test(input.worker) && !['local-b', 'local-main'].includes(input.worker), 'Choose a separate worker ID');
      check(!data.keys[input.worker], 'Worker has already been paired', 409);
      const key = token();
      data.keys[input.worker] = key;
      event(data, '已创建配对', input.worker);
      return { key, worker: input.worker };
    }));
    return json(res, { error: 'Unknown manager route' }, 404);
  }

  const wrapped = (req, res) => handle(req, res).catch(error => {
    if (!res.headersSent) json(res, { error: error.message }, error.status || 500);
    else res.end();
  });
  const server = legacyCert
    ? secureServer({ cert:legacyCert, key:readFileSync(resolve(options.key)) }, wrapped)
    : createServer(wrapped);
  server.once('listening',()=>{
    if(legacyCert&&privateIpv4(options.bind))lan={url:'https://'+options.bind+':'+server.address().port,cert:legacyCert};
    else if(!legacyCert&&existsSync(lanConfig)){
      try{
        const {host}=JSON.parse(readFileSync(lanConfig,'utf8'));
        if(lanAddresses().includes(host))enableLan(host).catch(error=>console.error('MergeBees LAN listener:',error.message));
      }catch(error){console.error('MergeBees LAN configuration:',error.message);}
    }
  });
  server.listen(Number(options.port || 4381), options.bind || '127.0.0.1');
  server.once('close', () => {
    if(managedServer){
      managedServer.close(()=>state.close());
      managedServer.closeAllConnections();
    }else state.close();
  });
  if (options['local-port']) {
    const local = createServer(wrapped);
    local.listen(Number(options['local-port']), '127.0.0.1');
    server.once('close', () => local.close());
  }
  return server;
}
