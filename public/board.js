const select = id => document.getElementById(id);
const number = new Intl.NumberFormat('zh-CN');
const clock = new Intl.DateTimeFormat('zh-CN', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
const date = new Intl.DateTimeFormat('zh-CN', { month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit' });
const labels = { planned: '待派发', queued: '排队中', running: '执行中', done: '已交付', failed: '需要处理', superseded: '已被新版取代' };
let key = sessionStorage.getItem('swarm-board') || '';
if (/^#[a-f0-9]{48}$/.test(location.hash)) {
  key = location.hash.slice(1);
  sessionStorage.setItem('swarm-board', key);
  history.replaceState(null, '', location.pathname);
}

function node(tag, text, cls) {
  const item = document.createElement(tag);
  if (text !== undefined && text !== null) item.textContent = text;
  if (cls) item.className = cls;
  return item;
}

function badge(text, style = '') { return node('span', text, `badge ${style}`); }
function empty(text) { return node('p', text, 'empty'); }
function activity(text = '') {
  if (text.includes('model_not_in_accessible_catalog')) return '账号或客户端无权使用所选模型';
  if (text.includes('usage_limit_reached') || text.includes('out of credits')) return '已达到账号使用上限';
  return text;
}
function time(ms) {
  if (!Number.isFinite(ms)) return '—';
  const seconds = Math.max(0, Math.round(ms / 1000));
  return seconds < 60 ? `${seconds} 秒` : `${Math.floor(seconds / 60)} 分 ${seconds % 60} 秒`;
}

function metric(name, value, detail) {
  const card = node('div', null, 'metric');
  card.append(node('span', name), node('strong', value), node('small', detail));
  return card;
}

function render(data) {
  const { project, tasks, runs, agents, accounts, metrics, events, integration } = data;
  const active = Object.values(agents).filter(x => Date.now() - Date.parse(x.lastAt) < 35_000);
  select('title').textContent = project ? 'OCR 批处理进度页' : '协作工作台';
  select('requirement').textContent = project?.requirement || '还没开工。从 MergeBees 选一条对话开始。';
  select('revision').textContent = project ? `需求 v${project.revision}` : '待绑定';
  select('thread').textContent = project ? `原对话 · ${project.thread.slice(-8)}` : '';
  const running = Object.values(runs).filter(run => run.status === 'running').length;
  const duration = metrics.durationMs ?? (project ? Date.now() - Date.parse(project.startedAt) : null);
  select('summary').replaceChildren(
    metric('在线执行端', String(active.length), `连接 ${new Set(active.map(x => x.machine)).size} 台设备`),
    metric('执行中的会话', String(running), metrics.overlapMs == null ? `${metrics.attempts} 次执行记录` : `双机重叠 ${time(metrics.overlapMs)}`),
    metric('工作会话 Token', metrics.totalTokens == null ? '—' : number.format(metrics.totalTokens),
      `${metrics.withUsage}/${metrics.attempts} 次有用量数据`),
    metric('任务用时', time(duration), metrics.durationMs == null ? '自绑定原对话起' : '从绑定到集成验收'),
  );

  const flow = select('flow');
  flow.replaceChildren();
  if (!project) flow.append(empty('还没有任务'));
  else {
    const manager = node('div', null, 'manager');
    manager.append(node('span', null, 'dot live'), node('strong', `${project.account} · 总管`), node('span', `基线 ${project.base.slice(0, 8)}`, 'mono'));
    const list = node('div', null, 'task-list');
    for (const task of Object.values(tasks)) {
      const run = runs[task.history.at(-1)];
      const card = node('article', null, 'task');
      const row = node('div', null, 'row');
      row.append(badge(labels[task.status] || task.status, task.status === 'failed' ? 'error' : task.status === 'planned' ? 'muted' : ''), node('span', `v${task.revision}`, 'secondary'));
      card.append(row, node('h3', task.title), node('p', `${agents[task.target]?.machine || task.target || '等待分配'} · ${agents[task.target]?.account || '账号待连接'}`));
      if (run) {
        card.append(node('p', `会话 ${run.thread?.slice(-8) || '等待启动'}`, 'mono truncate'));
        const progress = activity(run.activity);
        const status = node('p', run.revision === task.revision ? progress : `上一版本 · ${progress}`, 'activity');
        if (progress !== run.activity) status.title = run.activity;
        card.append(status);
        const usage = run.usage?.totalTokens;
        card.append(node('p', `${time(run.durationMs ?? Date.now() - Date.parse(run.startedAt))} · ${usage == null ? 'Token 待上报' : `${number.format(usage)} tokens`}`));
      }
      list.append(card);
    }
    const end = node('div', null, 'integration');
    end.append(node('strong', '合并与验收'), badge(integration ? integration.stale ? '结果已过期' : integration.ok ? '通过' : '未通过' : '等待代码交付', integration && !integration.ok ? 'error' : 'muted'));
    flow.append(manager, list, end);
    if (integration) {
      const details = node('details', null, 'validation');
      details.append(node('summary', `查看验收 ${integration.commit?.slice(0, 8) || ''}`));
      const checks = node('ul');
      for (const line of integration.cases || []) checks.append(node('li', line));
      if (integration.log) details.append(node('pre', integration.log));
      details.append(checks);
      flow.append(details);
    }
  }

  const deviceList = Object.values(agents);
  select('device-count').textContent = `${active.length} 在线`;
  select('devices').replaceChildren(...(deviceList.length ? deviceList.map(worker => {
    const block = node('article', null, 'device');
    const row = node('div', null, 'row');
    const availability = !active.includes(worker) ? '离线' : !worker.healthy ? '待登录' : worker.quotaBlocked ? '额度用尽' : '在线';
    row.append(node('strong', worker.machine), badge(availability, worker.quotaBlocked ? 'error' : 'muted'));
    const job = Object.values(runs).find(run => run.worker === worker.id && run.status === 'running');
    block.append(row, node('p', `${worker.id} · ${worker.account} · ${worker.platform}`));
    if (worker.error) block.append(node('p', worker.error));
    else if (job) block.append(node('p', job.activity));
    return block;
  }) : [empty('等待设备连接')]));

  const accountList = Object.values(accounts);
  select('accounts').replaceChildren(...(accountList.length ? accountList.map(account => {
    const block = node('article', null, 'account');
    const row = node('div', null, 'row');
    row.append(node('strong', account.label), node('span', account.source, 'secondary'));
    block.append(row);
    account.limits.forEach(limit => {
      const left = 100 - limit.used;
      const line = node('div', null, 'row limit');
      const name = limit.minutes % 1440 === 0 ? `${limit.minutes / 1440} 天窗口` : limit.minutes % 60 === 0 ? `${limit.minutes / 60} 小时窗口` : `${limit.minutes} 分钟窗口`;
      line.append(node('span', name), node('strong', `剩余 ${left}%`));
      const meter = node('div', null, 'meter');
      const bar = node('b');
      bar.style.width = `${left}%`;
      meter.append(bar);
      block.append(line, meter);
      if (limit.resetsAt) block.append(node('p', `重置于 ${date.format(new Date(limit.resetsAt * 1000))}`));
    });
    if (!account.limits.length) block.append(node('p', account.authenticated ? '额度未返回' : '等待登录'));
    block.append(node('p', `读取于 ${clock.format(new Date(account.at))}`));
    return block;
  }) : [empty('额度会随账号连接显示')]));

  select('event-count').textContent = `${events.length} 条`;
  select('events').replaceChildren(...(events.length ? events.slice(-20).reverse().map(entry => {
    const row = node('article', null, 'event');
    const detail = node('div');
    const description = node('p', activity(entry.detail));
    if (description.textContent !== entry.detail) description.title = entry.detail;
    detail.append(node('strong', entry.title), description);
    row.append(node('span', null, 'dot live'), detail, node('time', clock.format(new Date(entry.at))));
    return row;
  }) : [empty('暂无执行记录')]));
}

let busy = false;
async function update() {
  if (busy) return;
  busy = true;
  try {
    const response = await fetch('/api/state', { headers: key ? { Authorization: `Bearer ${key}` } : {}, signal: AbortSignal.timeout(3500) });
    if (!response.ok) throw new Error(response.status === 401 ? '请用 MergeBees 提供的看板链接打开。' : '暂时无法读取看板。');
    render(await response.json());
    select('warning').hidden = true;
    select('connection').classList.add('live');
    select('connection').lastChild.nodeValue = '实时连接';
  } catch (error) {
    select('warning').textContent = error.message;
    select('warning').hidden = false;
    select('connection').classList.remove('live');
    select('connection').lastChild.nodeValue = '连接中断';
  } finally { busy = false; }
}

select('refresh').addEventListener('click', update);
setInterval(update, 2500);
void update();
