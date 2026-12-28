import { randomUUID } from 'node:crypto';
import { mkdirSync, rmSync } from 'node:fs';
import { isAbsolute, join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { attach, event, now, roster, queue, validateDependencies } from './state.mjs';
import { check, git, home, sha, slug, token } from './util.mjs';

export const legacy = 'ocr-demo';

export function groups(state) {
  return [[legacy, state], ...Object.entries(state.collaborations || {})];
}

export function workspace(state, id = legacy) {
  if (id === legacy) return state;
  check(typeof id === 'string' && Object.hasOwn(state.collaborations || {}, id), '找不到此 Swarm 任务', 404);
  return state.collaborations[id];
}

export function workspaceRepo(id = legacy) {
  return id === legacy ? join(home, 'repository') : join(home, 'repositories', id);
}

export function locateRun(state, attempt) {
  for (const [id, group] of groups(state)) if (Object.hasOwn(group.runs, attempt)) return { id, group, run: group.runs[attempt] };
  return null;
}

const plain = (text, max) => typeof text === 'string' && text.trim().length > 0 && text.length <= max;
const threadId = /^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i;

export function createWorkspace(state, input) {
  const directory = roster(state);
  const pool = input.pool;
  const bindings=input.bindings || {};
  for(const [slot,key] of Object.entries(bindings)){
    check((slot===input.manager || Object.hasOwn(pool||{},slot)) && typeof key==='string' && /^[a-f0-9]{64}$/.test(key),'工作区绑定无效');
  }
  if (pool !== undefined) {
    check(pool && typeof pool === 'object' && !Array.isArray(pool) && Object.keys(pool).length, '请至少选择一个执行账号');
    for (const [worker, count] of Object.entries(pool)) {
      const slot = directory.agents[worker];
      check(slot?.enabled && directory.devices[slot.device]?.enabled, '所选账号或电脑已停用');
      check(Number.isInteger(count) && count >= 1 && count <= 8, '每个账号可选 1 至 8 个 Agent');
    }
  }
  check(threadId.test(input.thread || '') && plain(input.title, 90) && plain(input.requirement, 8000), '请选择已有会话并填写任务名称和目标');
  const manager=directory.agents[input.manager];
  check(input.manager === 'manager' || (manager?.profile && (!manager.driver || manager.driver==='codex')), '主会话需要本机 Codex');
  check(typeof input.cwd === 'string' && isAbsolute(input.cwd), '请选择已有克隆的 Git 仓库绝对路径');
  const source = git(resolve(input.cwd), 'rev-parse', '--show-toplevel');
  const id = `swarm-${randomUUID()}`;
  const repo = workspaceRepo(id);
  mkdirSync(repo, { recursive: true });
  git(repo, 'init', '-b', 'main');
  git(repo, '-c', `safe.directory=${source.replaceAll('\\', '/')}`, 'fetch', '--depth=1', '--no-tags', pathToFileURL(source).href, 'HEAD');
  const upstream = git(repo, 'rev-parse', 'FETCH_HEAD');
  const base = git(repo, 'commit-tree', 'FETCH_HEAD^{tree}', '-m', 'Snapshot of selected Swarm repository');
  check(sha.test(base), '无法准备项目快照');
  git(repo, 'update-ref', 'refs/heads/main', base);
  const scope = { project: null, tasks: {}, runs: {}, events: [], integration: null };
  attach(scope, { thread: input.thread, account: input.manager === 'manager' ? 'Codex A' : roster(state).agents[input.manager].label,
    requirement: input.requirement.trim(), base, tasks: [] });
  scope.project = { ...scope.project, id, title: input.title.trim(), manager: input.manager, upstream, acceptance: 'review', source };
  if (pool) scope.project.pool = pool;
  scope.project.bindings=bindings;
  state.collaborations ||= {};
  state.collaborations[id] = scope;
  return { id, project: scope.project };
}

export function planWorkspace(state, input) {
  check(typeof input.workspace === 'string' && input.workspace !== legacy, '请选择新建的 Swarm 任务');
  const scope = workspace(state, input.workspace);
  const plan = input.tasks;
  check(Array.isArray(plan) && plan.length > 0, '至少添加一个子任务');
  const directory = roster(state);
  const dependencies = new Map();
  for (const item of plan) {
    check(typeof item?.id === 'string' && slug.test(item.id) && !Object.hasOwn(scope.tasks, item.id), '子任务 ID 无效或已存在');
    check(plain(item.title, 100) && plain(item.brief, 12000), '子任务需要名称及执行说明');
    check(Array.isArray(item.scope) && item.scope.length && item.scope.every(path => typeof path === 'string' && path.length <= 220 && !path.startsWith('/') && !path.includes('\\') && !path.includes(':') && path.replace(/\/$/, '').split('/').every(part => part && part !== '..' && part !== '.' && part.toLowerCase() !== '.git')), '请为子任务指定仓库内的文件或目录，目录以 / 结束');
    let worker = item.worker;
    const pool = scope.project.pool;
    check(!item.effort || ['low', 'medium', 'high'].includes(item.effort), '请选择 low、medium 或 high 推理强度');
    check(!worker || !pool || Object.hasOwn(pool, worker), '请先在协作团队中选择该执行端（包括 API）');
    if (pool && !worker) {
      const load = id => Object.values(scope.tasks).filter(task => task.target === id && task.status !== 'done').length / pool[id];
      worker = Object.keys(pool).filter(id => directory.agents[id]?.enabled && directory.devices[directory.agents[id].device]?.enabled)
        .sort((a, b) => load(a) - load(b))[0];
      check(worker, '所选的执行账号已全部停用');
    }
    const slot = directory.agents[worker];
    check(!worker || (slot?.enabled && directory.devices[slot.device]?.enabled), '执行账号不可用');
    scope.tasks[item.id] = { id: item.id, title: item.title.trim(), brief: item.brief.trim(), scope: item.scope, effort: item.effort || 'low', revision: scope.project.revision, status: 'planned', head: null, checkpoint: null, history: [] };
    if (item.dependsOn !== undefined) dependencies.set(item.id, item.dependsOn);
    if (worker) queue(scope, item.id, worker, directory);
  }
  validateDependencies(scope.tasks, dependencies);
  for (const [id, upstream] of dependencies) scope.tasks[id].dependsOn = upstream;
  if (scope.integration) scope.integration.stale = true;
  event(scope, '已更新分工', plan.map(item => item.title).join('、'), { revision: scope.project.revision });
  scope.project.updatedAt = now();
  return { workspace: input.workspace, tasks: Object.values(scope.tasks) };
}

export function startFromChat(state, input) {
  check(threadId.test(input.requestId || ''), '请为本次派工提供一枚 UUID，请求重试时沿用它');
  const previous = Object.values(state.collaborations || {}).find(group => group.project?.chatRequest === input.requestId);
  if (previous) {
    check(previous.project.thread === input.thread, '这次派工已绑定到另一条 Codex 对话', 409);
    return { workspace: previous.project.id, reused: true, tasks: Object.values(previous.tasks) };
  }
  const manager = input.manager || 'manager';
  const pool = input.pool ?? { [manager === 'manager' ? 'local-main' : manager]: 1 };
  if (Object.hasOwn(pool || {}, 'local-main')) state.keys['local-main'] ||= token();
  const created = createWorkspace(state, { ...input, pool, manager });
  try {
    const result = planWorkspace(state, { workspace: created.id, tasks: input.tasks });
    const group = workspace(state, created.id);
    group.project.chatRequest = input.requestId;
    group.project.origin = 'codex-chat';
    group.project.managerQueuedAt = now();
    event(group, '从 Codex 派工', group.project.title);
    return { ...result, reused: false };
  } catch (error) {
    rmSync(workspaceRepo(created.id), { recursive: true, force: true });
    throw error;
  }
}

export function publicWorkspaces(state, omitSource = true) {
  return groups(state).filter(([, value]) => value.project).map(([id, value]) => {
    const { source, ...project } = value.project;
    const runs = Object.fromEntries(Object.entries(value.runs).map(([attempt, { messages, ...run }]) => [attempt, run]));
    return { id, project: id === legacy ? { title: 'OCR 批处理进度页', manager: 'manager', ...project } : (omitSource ? project : value.project),
      tasks: value.tasks, runs, events: value.events.slice(-40), integration: value.integration };
  });
}
