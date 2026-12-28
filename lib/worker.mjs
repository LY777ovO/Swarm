import { createServer } from 'node:http';
import { cpSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { hostname, platform } from 'node:os';
import { Codex, profilePath } from './codex.mjs';
import {clients, checkClient, clientTurn} from './clients.mjs';
import { apiTurn, isApi, scopedEditMessages, applyScopedEdits } from './api-worker.mjs';
import { visibleMessage,profileFingerprint } from './manager.mjs';
import { check, git, home, request, root, save, sha, sleep, slug } from './util.mjs';

const usageFields = ['inputTokens', 'cachedInputTokens', 'outputTokens', 'reasoningOutputTokens', 'totalTokens'];
const assets = { '/': ['index.html', 'text/html'], '/style.css': ['style.css', 'text/css'], '/board.js': ['board.js', 'text/javascript'] };

function startViewer(port, endpoint, worker, key) {
  const server = createServer(async (req, res) => {
    if (req.headers.host !== `127.0.0.1:${port}` || req.method !== 'GET') return res.writeHead(403).end();
    res.setHeader('Cache-Control', 'no-store');
    res.setHeader('X-Content-Type-Options', 'nosniff');
    res.setHeader('Content-Security-Policy', "default-src 'self'; object-src 'none'; frame-ancestors 'none'");
    try {
      if (req.url === '/api/state') {
        const data = await request(endpoint, key, '/worker/board', undefined, { 'x-swarm-worker': worker });
        return res.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' }).end(JSON.stringify(data));
      }
      if (!Object.hasOwn(assets, req.url)) return res.writeHead(404).end();
      const [file, type] = assets[req.url];
      const content = readFileSync(join(root, 'public', file));
      return res.writeHead(200, { 'Content-Type': `${type}; charset=utf-8` }).end(content);
    } catch {
      return res.writeHead(502).end('MergeBees hub unavailable');
    }
  });
  server.on('error', error => console.warn(`Local board: ${error.message}`));
  server.listen(port, '127.0.0.1', () => console.log(`MergeBees board: http://127.0.0.1:${port}`));
  return server;
}

export async function runWorker(opts) {
  const { id = 'local-b', account = 'B', url = 'http://127.0.0.1:4381', driver = 'codex' } = opts;
  check(slug.test(id), 'Invalid worker ID');
  const endpoint = new URL(url);
  check(endpoint.protocol === 'https:' || (endpoint.protocol === 'http:' && ['127.0.0.1', 'localhost', '[::1]'].includes(endpoint.hostname)), 'Remote workers require an HTTPS hub');
  const key = opts.key || (opts['key-file'] && readFileSync(resolve(opts['key-file']), 'utf8').trim());
  check(typeof key === 'string' && /^[a-f0-9]{48}$/.test(key), 'Worker pairing key required');
  const external=Object.hasOwn(clients,driver);
  const scopedFileDelivery=opts.delivery==='files';
  check(external || ['codex', 'test'].includes(driver), 'Unknown worker driver');
  let viewer;
  if (opts['viewer-port']) {
    const port = Number(opts['viewer-port']);
    check(Number.isSafeInteger(port) && port > 0 && port < 65536, 'Invalid viewer port');
    viewer=startViewer(port,endpoint,id,key);
  }
  const folder = resolve(opts.workspace || join(home, 'workers', id));
  const profile = resolve(opts['codex-home'] || profilePath(account));
  mkdirSync(folder, { recursive: true });
  const info = { worker: id, account, machine: hostname(), platform: platform(), kind: driver };
  const send = (path, input) => request(endpoint, key, path, { worker: id, ...input });
  const sessionsPath = join(folder, 'sessions.json');
  const sessions = existsSync(sessionsPath) ? JSON.parse(readFileSync(sessionsPath, 'utf8')) : {};
  let status = { authenticated: driver === 'test', limits: null };
  let stopRequested=false;
  if(opts['desktop-session']==='yes'){
    process.stdin.once('end',()=>{stopRequested=true;});
    process.stdin.resume();
  }
  let lastAccount = 0;
  let lastError = '';

  async function accountStatus() {
    if (driver === 'test' || Date.now() - lastAccount < 30_000) return;
    lastAccount = Date.now();
    if(external){status=await checkClient(driver,folder);return;}
    const bridge = new Codex({ profile, binary: opts.codex, cwd: folder });
    try {
      await bridge.init();
      const result = await bridge.account();
      const loginKey=profileFingerprint(await bridge.rpc('account/read',{refreshToken:false}));
      status = { loginKey,authenticated: result.authenticated, limits: result.limits, error: result.authenticated ? '' : '此 Codex 配置尚未登录' };
    } catch (error) {
      status = { authenticated: false, limits: null, error: error.message };
    } finally { bridge.close(); }
  }

  async function finish(job, data) {
    let error;
    for (const delay of [0, 500, 1500, 3000]) {
      if (delay) await sleep(delay);
      try { return await send('/worker/finish', { attempt: job.id, ...data }); }
      catch (failure) { error = failure; }
    }
    throw error;
  }

  async function execute(job) {
    check(slug.test(job.task) && sha.test(job.start) && /^[a-f0-9-]{36}$/.test(job.id), 'Invalid work order');
    const workspace = job.workspace || 'ocr-demo';
    check(workspace==='ocr-demo'||/^swarm-[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/.test(workspace), 'Invalid workspace');
    const sessionKey = workspace === 'ocr-demo' ? job.task : `${workspace}/${job.task}`;
    const cwd = join(folder, sessionKey);
    let context = sessions[sessionKey] || {};
    let usage = null;
    let latestTotal;
    let currentActivity = '获取起始代码';
    let pending = Promise.resolve();
    let bridge;
    let reportFailed = false;
    const transcript = new Map();
    const report = (activity = currentActivity) => {
      currentActivity = activity;
      const summary = { attempt: job.id, activity, usage, thread: context.thread, model: external ? (context.model || clients[driver].name) : opts.model || context.model || '', effort: driver==='codex'?(job.effort || 'low'):'', messages: Array.from(transcript.values()).slice(-15) };
      pending = pending.then(() => send('/worker/report', summary)).catch(error => {
        if (!reportFailed) console.warn(`${job.task}: ${error.message}`);
        reportFailed = true;
      });
      return pending;
    };
    const heartbeat = setInterval(() => void report(), 10_000);
    let lastEvent = 0;
    try {
      console.log(`${job.task} r${job.revision} started`);
      const bundle = join(folder, `${job.id}.input.bundle`);
      writeFileSync(bundle, await request(endpoint, key, `/worker/bundle/${job.id}`, undefined, { 'x-swarm-worker': id }));
      if (!existsSync(join(cwd, '.git'))) {
        mkdirSync(cwd, { recursive: true });
        git(cwd, 'init', '-b', 'swarm-local');
      }
      if (git(cwd, 'status', '--porcelain')) {
        git(cwd, 'add', '-A');
        git(cwd, 'commit', '-m', 'Preserve previous local working changes');
      }
      const ref = `refs/heads/swarm-export/${job.start}`;
      git(cwd, 'fetch', '--no-tags', bundle, ref);
      git(cwd, 'switch', '--detach', job.start);
      if (driver === 'test') {
        check(opts.fixture, 'Test driver requires a fixture');
        cpSync(resolve(opts.fixture, job.task), cwd, { recursive: true });
      } else if (external) {
        if(job.expected)check((await checkClient(driver,folder)).loginKey===job.expected,'CLI 登录已发生变化，已暂停执行');
        await report('正在读取项目并修改文件');
        const text='在隔离项目中完成以下任务，仅修改范围 '+job.scope.join(', ')+'。请勿提交、推送或访问项目外的文件。\n'+job.brief;
        const result=isApi(driver)?await apiTurn(driver,cwd,job):await clientTurn(driver,cwd,text,context.thread);
        if(result.usage)usage=result.usage;
        context={...context,thread:result.thread,model:result.model};
        sessions[sessionKey]=context;
        save(sessionsPath,sessions);
        transcript.set('request',{id:'request',role:'user',text:job.brief});
        transcript.set('response',{id:'response',role:'assistant',text:result.text});
        await report('检查文件变动');
      } else {
        bridge = new Codex({ profile, binary: opts.codex, cwd });
        await bridge.init();
        if(job.expected)check(profileFingerprint(await bridge.rpc('account/read',{refreshToken:false}))===job.expected,'工作区已切换，暂停执行');
        const baseline = context.total;
        const prior = context.thread;
        const prompt = `你是 MergeBees 上的协作开发 Agent。任务 ${job.task}，需求版本 ${job.revision}，基线 ${job.start}。\n` +
          `工作区是隔离副本。只能改这些文件或目录：${job.scope.join(', ')}。` +
          `${workspace === 'ocr-demo' ? '使用 Node.js 标准库。' : '沿用当前仓库的技术和约定。'}保留已有更改。完成实现并执行适当的本地检查。` +
          `由 MergeBees 打包提交。不要推送或创建 PR。\n\n${job.brief}`;
        await report(prior ? '续跑原执行会话' : '开启执行会话');
        const selected = opts.model || context.model || undefined;
        const input=scopedFileDelivery?scopedEditMessages(cwd,job).map(message=>message.content).join('\n\n'):prompt;
        let answer='';
        await bridge.execute({ cwd, previous: prior, model: selected, prompt:input, effort:job.effort, readOnly:scopedFileDelivery, onThread: async thread => {
          context = { ...context, thread };
          sessions[sessionKey] = context;
          save(sessionsPath, sessions);
          await report('阅读任务与代码');
        }, onNotify: (method, params) => {
          if (method === 'item/completed') {
            if(scopedFileDelivery&&params.item?.type==='agentMessage'&&(!params.item.phase||params.item.phase==='final_answer')){
              answer=params.item.text;
            }
            const message = visibleMessage(params.item);
            if (message?.id && message.text.trim()) {
              transcript.set(message.id, message);
              if (transcript.size > 15) transcript.delete(transcript.keys().next().value);
              void report();
            }
          }
          if (method === 'thread/tokenUsage/updated') {
            latestTotal = params.tokenUsage?.total;
            if (latestTotal) {
              const delta = {};
              for (const field of usageFields) {
                if (Number.isSafeInteger(latestTotal[field])) delta[field] = Math.max(0, latestTotal[field] - (baseline?.[field] || 0));
              }
              if (Object.keys(delta).length && (!prior || baseline)) usage = delta;
            }
          }
          if (method !== 'item/started' || Date.now() - lastEvent < 1000) return;
          const item = params.item || {};
          const activities = { commandExecution: '运行本地命令', fileChange: '修改代码', mcpToolCall: '调用工具', agentMessage: '撰写结果', plan: '更新执行计划' };
          if (item.type === 'fileChange' && Array.isArray(item.changes)) {
            const names = item.changes.map(change => String(change.path || '').split(/[\\/]/).at(-1)).filter(Boolean).slice(0, 4);
            if (names.length) activities.fileChange = `修改 ${names.join('、')}`;
          }
          if (item.type === 'commandExecution' && /\b(?:test|--check)\b/i.test(item.command || '')) activities.commandExecution = '运行测试或语法检查';
          if (activities[item.type]) { lastEvent = Date.now(); void report(activities[item.type]); }
        } });
        if(scopedFileDelivery){
          const json=answer.trim().replace(/^```(?:json)?\s*([\s\S]*?)\s*```$/i,'$1');
          applyScopedEdits(cwd,job.scope,JSON.parse(json));
        }
        context.model = selected;
      }
      const changed = git(cwd, 'status', '--porcelain');
      if (changed) {
        git(cwd, 'add', '-A');
        git(cwd, 'commit', '-m', `MergeBees ${job.task}: requirement revision ${job.revision}`);
      }
      const head = git(cwd, 'rev-parse', 'HEAD');
      check(head !== job.start, 'Agent did not produce a code change');
      await report('提交任务改动');
      const out = join(folder, `${job.id}.output.bundle`);
      const outRef = `refs/heads/swarm-out/${job.id}`;
      git(cwd, 'update-ref', outRef, head);
      git(cwd, 'bundle', 'create', out, outRef, '^'+job.start);
      const received = await finish(job, { head, bundle: readFileSync(out).toString('base64'), detail: `提交 ${head.slice(0, 8)}` });
      console.log(`${job.task} r${job.revision}: ${received.status} ${head.slice(0, 8)}`);
    } catch (error) {
      console.error(`${job.task} r${job.revision}: ${error.message}`);
      await finish(job, { detail: error.message }).catch(err => console.error(err.message));
    } finally {
      if (latestTotal && context.thread) {
        sessions[sessionKey] = { ...context, total: latestTotal };
        save(sessionsPath, sessions);
      }
      clearInterval(heartbeat);
      await pending;
      bridge?.close();
    }
  }

  const active = new Set();
  try {
    while (!stopRequested) {
      try {
        await accountStatus();
        if (stopRequested) break;
        const { job, waited } = await send('/worker/claim', { ...info, ...status, workspaceProtocol: 2, parallel: true,wait:opts.once!=='yes' });
        if (lastError) console.log(`Connected: ${id}`);
        lastError = '';
        if (job) {
          if (opts.once === 'yes') return await execute(job);
          const task = execute(job).catch(error => console.error(error.message)).finally(() => active.delete(task));
          active.add(task);
          if (active.size >= 8) await Promise.race(active);
          continue;
        }
        if (opts.once === 'yes') return;
        if(waited)continue;
      } catch (error) {
        if (lastError !== error.message) console.error(`${id}: ${error.message}`);
        lastError = error.message;
        if (opts.once === 'yes') throw error;
        if (error.message.includes('Worker is not paired')) return;
      }
      await sleep(1500);
    }
  } finally {
    await Promise.allSettled(active);
    if(viewer){viewer.close();viewer.closeAllConnections();}
    if(opts['desktop-session']==='yes')process.stdin.pause();
  }
}
