import { DatabaseSync } from 'node:sqlite';
import { check, slug } from './util.mjs';

export const now = () => new Date().toISOString();
export const workerDrivers=['codex','claude','cursor','agy','trae','deepseek','openai','compatible'];
const copy = value => JSON.parse(JSON.stringify(value));

export function openState(file) {
  const db = new DatabaseSync(file);
  db.exec('PRAGMA journal_mode=WAL; CREATE TABLE IF NOT EXISTS workspace (id INTEGER PRIMARY KEY, data TEXT NOT NULL)');
  db.prepare('INSERT OR IGNORE INTO workspace VALUES(1, ?)').run(JSON.stringify({ project: null, tasks: {}, runs: {}, agents: {}, accounts: {}, events: [], integration: null, keys: {} }));
  const read = () => JSON.parse(db.prepare('SELECT data FROM workspace WHERE id=1').get().data);
  const mutate = operation => {
    db.exec('BEGIN IMMEDIATE');
    try {
      const state = read();
      const output = operation(state);
      db.prepare('UPDATE workspace SET data=? WHERE id=1').run(JSON.stringify(state));
      db.exec('COMMIT');
      return copy(output ?? {});
    } catch (error) {
      db.exec('ROLLBACK');
      throw error;
    }
  };
  return { read, mutate, close: () => db.close() };
}

export function event(state, title, detail = '', fields = {}) {
  state.events.push({ at: now(), title, detail, ...fields });
  if (state.events.length > 300) state.events.splice(0, state.events.length - 300);
}

export function requireTask(state, id) {
  check(typeof id === 'string' && slug.test(id) && Object.hasOwn(state.tasks, id), 'Unknown task', 404);
  return state.tasks[id];
}

export function attach(state, { thread, account, requirement, base, tasks }) {
  check(!state.project, 'This MergeBees workspace already has a project', 409);
  check(typeof thread === 'string' && thread.length > 5, 'Manager thread ID required');
  check(typeof account === 'string' && account.length > 0, 'Manager account label required');
  check(typeof requirement === 'string' && requirement.trim(), 'Requirement required');
  state.project = { thread, account, requirement, base, revision: 1, startedAt: now(), acceptance: 'progress' };
  for (const plan of tasks) {
    state.tasks[plan.id] = { ...plan, account: null, revision: 1, status: 'planned', head: null, checkpoint: null, history: [] };
  }
  event(state, '已绑定负责人会话', requirement);
  return state.project;
}

export function queue(state, id, target, directory = roster(state)) {
  const task = requireTask(state, id);
  check(typeof target === 'string' && slug.test(target), 'Invalid worker ID');
  const worker = directory.agents[target];
  if (['deepseek','openai','compatible'].includes(worker?.driver)) {
    check(Object.hasOwn(state.project?.pool || {}, target), '请先在协作团队中明确选择 API 工蜂');
  }
  if (state.project?.pool) check(Object.hasOwn(state.project.pool, target), '执行账号不在本次选择的团队中');
  check(!worker || (worker.enabled && directory.devices[worker.device]?.enabled), '该设备或智能体已停用', 409);
  check(['planned', 'failed', 'queued'].includes(task.status), 'Task must be planned, queued or failed', 409);
  task.target = target;
  task.queuedAt = now();
  task.status = 'queued';
  delete task.handoffError;
  event(state, '已派发任务', task.title, { task: id, worker: target });
  return task;
}

export function validateDependencies(tasks, changes) {
  for (const [id, upstream] of changes) {
    check(Array.isArray(upstream) && new Set(upstream).size === upstream.length &&
      upstream.every(dependency => typeof dependency === 'string' && dependency !== id && Object.hasOwn(tasks, dependency)),
      '依赖必须是同一协作项目中的其他任务，且不能重复');
  }
  const visiting = new Set();
  const visited = new Set();
  const visit = id => {
    check(!visiting.has(id), '任务依赖形成了循环');
    if (visited.has(id)) return;
    visiting.add(id);
    for (const upstream of changes.get(id) ?? tasks[id].dependsOn ?? []) visit(upstream);
    visiting.delete(id);
    visited.add(id);
  };
  for (const id of changes.keys()) visit(id);
}

export function waitingForDependencies(state, task) {
  return (task.dependsOn || []).filter(id => state.tasks[id]?.status !== 'done' || !state.tasks[id]?.head);
}

function requeueAffected(state, changed, revision) {
  const affected = new Set(changed);
  for (const id of affected) {
    for (const task of Object.values(state.tasks)) {
      if (task.dependsOn?.includes(id)) affected.add(task.id);
    }
  }
  for (const id of affected) {
    const task = state.tasks[id];
    task.revision = revision;
    task.checkpoint = task.head || task.checkpoint;
    task.head = null;
    delete task.handoffError;
    task.status = task.target ? 'queued' : 'planned';
    task.queuedAt = now();
  }
  if (state.integration) state.integration = { ...state.integration, stale: true };
  return [...affected];
}

export function addDependencies(state, id, upstream) {
  const task = requireTask(state, id);
  const proposed = new Map([[id, upstream]]);
  validateDependencies(state.tasks, proposed);
  const combined = [...new Set([...(task.dependsOn || []), ...upstream])];
  if (combined.length === (task.dependsOn || []).length) return task;
  validateDependencies(state.tasks, new Map([[id, combined]]));
  task.dependsOn = combined;
  const affected = requeueAffected(state, [id], ++state.project.revision);
  event(state, '已绑定上游任务', task.title || id, { task: id, affected });
  return task;
}

export function revise(state, { change, updates, acceptance }) {
  check(state.project, 'No attached project', 409);
  check(typeof change === 'string' && change.trim() && change.length < 4000, 'Write the approved requirement change');
  check(Array.isArray(updates) && updates.length > 0 && updates.length <= Object.keys(state.tasks).length, 'List the affected task instructions');
  if (acceptance !== undefined) check(['progress', 'retry'].includes(acceptance), 'Unknown acceptance profile');
  const ids = new Set();
  for (const { id, brief } of updates) {
    requireTask(state, id);
    check(!ids.has(id) && typeof brief === 'string' && brief.trim() && brief.length <= 8000, 'Invalid task revision');
    ids.add(id);
  }
  const revision = ++state.project.revision;
  state.project.requirement += `\n${change}`;
  if (acceptance) state.project.acceptance = acceptance;
  for (const { id, brief } of updates) {
    state.tasks[id].brief += `\n更新需求（第 ${revision} 版）\n${brief}`;
  }
  const affected = requeueAffected(state, ids, revision);
  event(state, '负责人更新需求', change, { revision, affected });
  return state.project;
}

export function claim(state, worker, eligible, attempt, device = state.agents?.[worker], prepare) {
  const running = Object.values(state.runs).filter(run => run.status === 'running');
  const capacity = state.project?.pool?.[worker] ?? 1;
  if (running.filter(run => run.worker === worker).length >= capacity) return { job: null };
  let task, handoff;
  for (const candidate of Object.values(state.tasks)) {
    if (candidate.target !== worker || candidate.status !== 'queued' ||
        running.some(run => run.task === candidate.id) || !eligible(candidate) ||
        waitingForDependencies(state, candidate).length) continue;
    if (candidate.dependsOn?.length) {
      if (!prepare) continue;
      try { handoff = prepare(candidate, candidate.checkpoint || state.project.base); }
      catch (error) {
        candidate.status = 'failed';
        candidate.handoffError = error.message;
        event(state, '上游代码交接失败', error.message, { task: candidate.id, worker });
        continue;
      }
    }
    task = candidate;
    break;
  }
  if (!task) return { job: null };
  const startedAt = now();
  const run = {
    id: attempt, task: task.id, worker, revision: task.revision, status: 'running',
    machine: device?.machine || null, driver: device?.kind || null,
    startedAt, lastAt: startedAt, activity: '准备工作区', usage: null, thread: null,
    start: handoff?.start || task.checkpoint || state.project.base, durationMs: null,
  };
  if (handoff) run.dependencies = handoff.dependencies;
  state.runs[attempt] = run;
  task.status = 'running';
  task.history.push(attempt);
  state.integration = state.integration && { ...state.integration, stale: true };
  event(state, '会话开始执行', task.title, { task: task.id, worker, attempt });
  const brief = handoff ? task.brief + '\n\n' + handoff.summary : task.brief;
  return { job: { ...run, title: task.title, scope: task.scope, brief, effort: task.effort || 'low', base: state.project.base } };
}

export function settle(state, run, result) {
  check(run.status === 'running', 'Attempt is no longer active', 409);
  const task = state.tasks[run.task];
  const current = task.revision === run.revision && task.history.at(-1) === run.id;
  run.status = current ? (result.head ? 'done' : 'failed') : 'superseded';
  run.head = result.head || null;
  run.activity = result.detail || (result.head ? '已提交代码' : '执行失败');
  run.endedAt = now();
  run.durationMs = Date.parse(run.endedAt) - Date.parse(run.startedAt);
  if (result.head && (current || (task.status === 'queued' && task.history.at(-1) === run.id))) task.checkpoint = result.head;
  if (current) {
    task.status = run.status;
    task.head = run.head;
  }
  event(state, current ? (result.head ? '已交付代码' : '执行失败') : '旧版本执行结束', run.activity, { task: run.task, worker: run.worker });
  return { status: run.status };
}

export function board(state) {
  const { keys, runs, collaborations, ...publicState } = state;
  const active = Object.values(state.runs);
  const withUsage = active.filter(run => run.usage);
  const totals = {};
  for (const key of ['totalTokens', 'inputTokens', 'cachedInputTokens', 'outputTokens', 'reasoningOutputTokens']) {
    totals[key] = withUsage.length ? withUsage.reduce((sum, run) => sum + (run.usage[key] || 0), 0) : null;
  }
  const points = withUsage.flatMap(run => [
    { at: Date.parse(run.startedAt), machine: run.machine, delta: 1 },
    { at: run.endedAt ? Date.parse(run.endedAt) : Date.now(), machine: run.machine, delta: -1 },
  ]).filter(point => point.machine).sort((a, b) => a.at - b.at);
  let overlapMs = 0;
  let previous = points[0]?.at;
  const machines = new Map();
  for (const point of points) {
    if (machines.size >= 2) overlapMs += point.at - previous;
    const count = (machines.get(point.machine) || 0) + point.delta;
    if (count) machines.set(point.machine, count); else machines.delete(point.machine);
    previous = point.at;
  }
  const summaries = Object.fromEntries(Object.entries(runs).map(([id, { messages, ...run }]) => [id, run]));
  return { ...publicState, runs: summaries, roster: roster(state), metrics: { ...totals, withUsage: withUsage.length, attempts: active.length,
    overlapMs: new Set(points.map(point => point.machine)).size >= 2 ? overlapMs : null,
    durationMs: state.project && state.integration && !state.integration.stale
      ? Date.parse(state.integration.finishedAt) - Date.parse(state.project.startedAt) : null } };
}

export function roster(state) {
  const settings = state.roster || { devices: {}, agents: {} };
  const devices = { local: { id: 'local', label: '本机', enabled: true, local: true }, ...settings.devices };
  const agents = { 'local-b': { id: 'local-b', label: 'Codex B', device: 'local', profile: 'B', enabled: true }, ...settings.agents };
  for (const id of Object.keys(state.keys)) {
    if (id === 'local-main') {
      agents[id] = { id, label: '桌面账号', device: 'local', profile: null, enabled: true };
      continue;
    }
    if (agents[id]) continue;
    devices[id] ||= { id, label: id === 'pc-2' ? '第二台电脑' : id, enabled: true };
    agents[id] = { id, label: 'Codex', device: id, profile: null, enabled: true };
  }
  return { devices, agents };
}

export function setRoster(state, input, key) {
  const data = roster(state);
  const { action, kind, id } = input;
  if (action === 'remove') {
    check(['agents','devices'].includes(kind) && typeof id === 'string' && slug.test(id), '无效的设备或账号标识');
    check(!['local','local-main','local-b'].includes(id), '此项是内置连接，请停用或隐藏');
    if (!Object.hasOwn(data[kind], id)) return { removed: [], alreadyRemoved: true };
    const ids = kind === 'agents' ? [id] : Object.keys(data.agents).filter(a => data.agents[a].device === id);
    const pending = [];
    const scopes = [['ocr-demo', state], ...Object.entries(state.collaborations || {})];
    for (const [workspace, work] of scopes) {
      check(!Object.values(work.runs || {}).some(run => ids.includes(run.worker) && run.status === 'running'), '有任务正在执行，结束后可移除', 409);
      for (const task of Object.values(work.tasks || {})) {
        if (!ids.includes(task.target)) continue;
        check(task.status !== 'running', '正在执行「' + task.title + '」，结束后可移除', 409);
        if (task.status === 'queued') pending.push({work, task, key: [workspace,task.id,task.target,task.queuedAt].join('/')});
      }
    }
    const accepted = input.releaseQueued ?? [];
    check(Array.isArray(accepted) && accepted.length === pending.length && pending.every(p => accepted.includes(p.key)),
      '排队任务发生变化，请刷新后重新确认移除', 409);
    for (const {work,task} of pending) {
      event(work, '连接已移除，任务待分配', task.title, {task:task.id, worker:task.target});
      task.status = 'planned';
      task.target = null;
      task.queuedAt = null;
    }
    for (const [,work] of scopes) {
      if (work.project?.pool) for (const slot of ids) delete work.project.pool[slot];
    }
    for (const slot of ids) {
      delete data.agents[slot];
      delete state.keys[slot];
      delete state.agents[slot];
      delete state.accounts[slot];
      if(state.workerBindings)delete state.workerBindings[slot];
    }
    if (kind === 'devices') delete data.devices[id];
    state.roster = data;
    event(state, '已移除连接', id);
    return { removed: ids };
  }
  check(['devices', 'agents'].includes(kind) && typeof id === 'string' && slug.test(id) && id !== 'local-main', '无效的设备或智能体');
  if (action === 'enable' || action === 'disable') {
    check(Object.hasOwn(data[kind], id), '找不到设备或智能体', 404);
    const item = data[kind][id];
    item.enabled = action === 'enable';
    state.roster = data;
    event(state, item.enabled ? '恢复派单' : '停止派单', item.label, { worker: id });
    return { item };
  }
  check(action === 'add' && typeof input.label === 'string' && input.label.trim() && input.label.length <= 60, '请输入名称');
  check(!Object.hasOwn(data.devices, id) && !Object.hasOwn(data.agents, id), '此名称已占用，请重试', 409);
  const device = kind === 'devices' ? id : input.device;
  if (kind === 'devices') data.devices[id] = { id, label: input.label.trim(), enabled: true };
  check(Object.hasOwn(data.devices, device) && data.devices[device].enabled, '请先选择可用设备');
  const local = data.devices[device].local === true;
  const profile = local ? input.profile : null;
  check(!local || (typeof profile === 'string' && /^[a-zA-Z0-9-]{1,24}$/.test(profile)), '账号代号只能使用字母、数字和连字符');
  const driver=input.driver || 'codex';
  const joined=input.joined===true&&kind==='devices';
  check(workerDrivers.includes(driver)&&(driver==='codex'||local||joined),'客户端执行方式无效');
  check(!input.loginKey||joined&&typeof input.loginKey==='string'&&/^[a-f0-9]{64}$/.test(input.loginKey),'账号标识无效');
  if(local)check(!Object.values(data.agents).some(a=>a.profile===profile),'此本地配置已经添加');
  const name={codex:'Codex',claude:'Claude Code',cursor:'Cursor',agy:'Antigravity',trae:'TRAE',deepseek:'DeepSeek',openai:'OpenAI',compatible:'Custom API'};
  data.agents[id] = { id, label:kind==='devices'?name[driver]:input.label.trim(),device,profile,enabled:true,driver };
  if(joined&&input.loginKey)(state.workerBindings||={})[id]=input.loginKey;
  state.keys[id] = key;
  state.roster = data;
  event(state, kind === 'devices' ? '添加设备' : '添加智能体', input.label.trim(), { worker: id });
  return { item: data[kind][id], agent: data.agents[id], key };
}
