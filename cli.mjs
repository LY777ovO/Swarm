import { readFileSync, writeFileSync, mkdirSync, existsSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { homedir,hostname } from 'node:os';
import { normalizeLimits, startHub } from './lib/hub.mjs';
import { serveMcp } from './lib/mcp.mjs';
import { runWorker } from './lib/worker.mjs';
import { managerHistory, managerIdentity, managerSessions, queueManager, startConversation } from './lib/manager.mjs';
import { credentials, home, options, request, check, save, root } from './lib/util.mjs';

const [command, ...args] = process.argv.slice(2);
try {
  const opts = options(args);
  const url = opts.url || 'http://127.0.0.1:4381';
  if (command === 'hub') {
    const remote = opts.bind && !['127.0.0.1', 'localhost', '::1'].includes(opts.bind);
    check(!remote || (opts.cert && opts.key), 'LAN listener requires a TLS certificate and key');
    const server = startHub(opts);
    server.on('listening', () => console.log('MergeBees hub listening on', server.address().address, server.address().port));
    server.on('error', error => { console.error(error.message); process.exitCode = 1; });
  } else if (command === 'worker') {
    await runWorker({ ...opts, key: opts.key || process.env.SWARM_JOINED_WORKER_KEY || (!opts['key-file'] && (!opts.id || opts.id === 'local-b') ? credentials().local : undefined) });
  } else if (command === 'join-lan') {
    const {redeemPairingCode}=await import('./lib/pairing.mjs');
    const input=JSON.parse(readFileSync(0,'utf8'));
    console.log(JSON.stringify(await redeemPairingCode(input.code,hostname(),input.driver,input.loginKey)));
  } else if (command === 'mcp') {
    serveMcp(url);
  } else if (command === 'connect-codex') {
    const { installCodexBridge } = await import('./lib/install-codex.mjs');
    console.log(JSON.stringify(installCodexBridge({ binary: opts.codex, profile: opts['codex-home'] })));
  } else if (command === 'restore-team') {
    const profile=resolve(opts['codex-home']);
    const expected=opts.expected,target=opts.target;
    check(process.platform==='win32'&&new RegExp('^codex-(?:B|local-[a-f0-9]{7})$').test((await import('node:path')).basename(profile)) &&
      (await import('node:path')).dirname(profile)===join(process.env.LOCALAPPDATA,'Swarm'),'只能切换 MergeBees 独立配置');
    const restored=await (await import('./lib/manager.mjs')).restoreTeam({profile,binary:opts.codex,cwd:root,expected,target});
    console.log(JSON.stringify(restored));
  } else if (command === 'client-check') {
    console.log(JSON.stringify(await (await import('./lib/clients.mjs')).checkClient(opts.driver,root)));
  } else if (command === 'client-login') {
    await (await import('./lib/clients.mjs')).loginClient(opts.driver,root,process.env,opts.console==='yes');
  } else if (command === 'board') {
    console.log(`${url}/#${credentials().view}`);
  } else if (['manager-history', 'manager-list', 'manager-send', 'manager-start', 'manager-identity','chat-models','chat-turn'].includes(command)) {
    const runtime = join(home, 'runtime', 'node_modules', '@openai', 'codex-win32-x64', 'vendor', 'x86_64-pc-windows-msvc', 'bin', 'codex.exe');
    const identity = { thread: opts.thread, profile: opts['codex-home'] || join(homedir(), '.codex'), binary: opts.codex || (existsSync(runtime) ? runtime : 'codex'), cwd: root };
    if(command==='manager-start' && process.env.MERGEBEES_PROJECT_DIR) identity.cwd=process.env.MERGEBEES_PROJECT_DIR;
    const reply = command.startsWith('chat-') ? await (await import('./lib/chat.mjs')).chat(identity,command)
      : command === 'manager-identity' ? await managerIdentity({ ...identity, quick: opts.quick === '1' }).then(({ rateLimits, ...account }) => ({ ...account, limits: normalizeLimits(rateLimits) }))
      : command === 'manager-history' ? await managerHistory(identity) : command === 'manager-list' ? await managerSessions(identity)
      : await (command === 'manager-start' ? startConversation : queueManager)({ ...identity, resume: true, text: readFileSync(0, 'utf8') });
    console.log(JSON.stringify(reply));
  } else if (command === 'pair') {
    check(opts.output && opts['remote-url']?.startsWith('https://'), 'Provide --output and --remote-url for a remote worker');
    const paired = await request(url, credentials().admin, '/api/pair', { worker: opts.id });
    mkdirSync(opts.output, { recursive: true });
    save(join(opts.output, 'pairing.json'), { id: paired.worker, url: opts['remote-url'] });
    writeFileSync(join(opts.output, 'worker.key'), paired.key, { mode: 0o600 });
    console.log(`Pairing credentials written to ${opts.output}`);
  } else {
    const path = { attach: '/api/attach', dispatch: '/api/dispatch', revise: '/api/revise', integrate: '/api/integrate', status: '/api/state', account: '/api/account', 'swarm-create': '/api/swarm-create', 'swarm-start': '/api/swarm-start', 'swarm-plan': '/api/swarm-plan', 'swarm-dependencies': '/api/swarm-dependencies' }[command];
    check(path, 'Commands: hub, board, mcp, worker, pair, attach, dispatch, revise, integrate, status, account');
    let input;
    if (command === 'attach') input = { thread: opts.thread || process.env.CODEX_THREAD_ID, account: opts.account || 'A · 原对话', requirement: opts.requirement };
    if (command === 'dispatch') input = { workspace: opts.workspace, task: opts.task, worker: opts.worker };
    if (['revise', 'account', 'swarm-create', 'swarm-start', 'swarm-plan', 'swarm-dependencies'].includes(command)) input = { ...JSON.parse(readFileSync(opts.file, 'utf8')), ...(opts.workspace ? { workspace: opts.workspace } : {}) };
    if (command === 'swarm-start') {
      input.thread ||= process.env.CODEX_THREAD_ID;
      if (input.team) await request(url, credentials().admin, '/api/chat-workers', {});
    }
    if (command === 'integrate') input = { workspace: opts.workspace };
    console.log(JSON.stringify(await request(url, credentials().admin, path, input), null, 2));
  }
} catch (error) {
  console.error(error.message);
  process.exitCode = 1;
}
