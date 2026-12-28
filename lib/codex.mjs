import { createInterface } from 'node:readline';
import { join } from 'node:path';
import { run } from './util.mjs';

export function codexEnvironment(profile) {
  const env = { ...process.env };
  for (const name of Object.keys(env)) {
    if (/^(SWARM_|CODEX_(THREAD_ID|SESSION_ID|TOOL_CALL_ID|HOME|APP_TOOLS_PIPE_PATH|INTERNAL_ORIGINATOR_OVERRIDE|CI)$|OPENAI_API_KEY$|DEEPSEEK_API_KEY$)/i.test(name)) delete env[name];
  }
  env.CODEX_HOME = profile;
  return env;
}

export class Codex {
  constructor({ profile, binary, cwd, sandbox = 'workspace-write' }) {
    this.id = 0;
    this.pending = new Map();
    this.notify = () => {};
    this.exit = null;
    this.process = run(binary || 'codex', [
      'app-server', '--listen', 'stdio://', '-c', `sandbox_mode="${sandbox}"`, '-c', 'approval_policy="never"',
    ], { cwd, env: codexEnvironment(profile), stdio: ['pipe', 'pipe', 'pipe'] });
    this.process.stderr.resume();
    this.process.stdin.on('error', error => this.close(error));
    this.process.on('error', error => this.close(error));
    this.process.on('exit', code => this.close(new Error(`Codex App Server exited (${code})`)));
    createInterface({ input: this.process.stdout }).on('line', line => this.receive(line));
  }

  receive(line) {
    let msg;
    try { msg = JSON.parse(line); } catch { return; }
    if (msg.method && msg.id !== undefined) {
      const approval = msg.method.endsWith('requestApproval');
      if (this.ask && ['item/commandExecution/requestApproval', 'item/fileChange/requestApproval'].includes(msg.method)) {
        Promise.resolve(this.ask(msg)).catch(() => false).then(ok => {
          if (!this.exit) this.write({ id: msg.id, result: { decision: ok ? 'accept' : 'decline' } });
        });
        return;
      }
      this.write(approval ? { id: msg.id, result: { decision: 'decline' } }
        : { id: msg.id, error: { code: -32601, message: 'This worker handles unattended coding only' } });
    } else if (msg.method) {
      this.notify(msg.method, msg.params || {});
    } else if (this.pending.has(msg.id)) {
      const { resolve, reject, timer } = this.pending.get(msg.id);
      clearTimeout(timer);
      this.pending.delete(msg.id);
      if (msg.error) reject(new Error(msg.error.message)); else resolve(msg.result);
    }
  }

  write(message) { this.process.stdin.write(`${JSON.stringify(message)}\n`); }

  rpc(method, params = {}) {
    if (this.exit) return Promise.reject(this.exit);
    return new Promise((resolve, reject) => {
      const id = ++this.id;
      const timer = setTimeout(() => {
        this.pending.delete(id);
        reject(new Error(`${method} timed out`));
      }, 20_000);
      this.pending.set(id, { resolve, reject, timer });
      this.write({ id, method, params });
    });
  }

  async init(experimental=false) {
    await this.rpc('initialize', { clientInfo: { name: 'swarm_local', title: 'MergeBees', version: '0.2.6' },...(experimental?{capabilities:{experimentalApi:true}}:{}) });
    this.write({ method: 'initialized' });
  }

  async account() {
    const login = await this.rpc('account/read', { refreshToken: false });
    const authenticated = Boolean(login?.account?.type);
    const limits = authenticated ? await this.rpc('account/rateLimits/read').catch(() => null) : null;
    return { authenticated, limits, identity: login?.account?.email || null };
  }

  async execute({ cwd, previous, model, prompt, onThread, onNotify, readOnly = false, options, ask, effort = 'low' }) {
    this.ask = ask;
    const data = previous
      ? await this.rpc('thread/resume', { threadId: previous, cwd })
      : await this.rpc('thread/start', { cwd, model });
    const thread = data.thread.id;
    await onThread(thread);
    let timer;
    let early;
    const notifications = new Promise((resolve, reject) => {
      early = reject;
      this.notify = (method, params) => {
        if (params.threadId && params.threadId !== thread) return;
        onNotify(method, params);
        if (method === 'turn/completed') resolve(params.turn);
      };
      timer = setTimeout(() => reject(new Error('Codex turn exceeded 12 minutes')), 720_000);
    });
    this.onDisconnect = early;
    try {
      const start = this.rpc('turn/start', {
        threadId: thread, input: options?.input || [{ type: 'text', text: prompt }], cwd, model,
        effort: options ? options.effort : effort, approvalPolicy: ask ? 'on-request' : 'never',
        ...(options ? {serviceTierForTurn: options.fast ? 'priority' : 'default'} : {}),
        sandboxPolicy: readOnly ? { type: 'readOnly' } : { type: 'workspaceWrite', writableRoots: [cwd], networkAccess: false },
      });
      const [, result] = await Promise.all([start, notifications]);
      if (result?.status !== 'completed') throw new Error(result?.error?.message || `Turn status ${result?.status || 'unknown'}`);
    } finally {
      clearTimeout(timer);
      this.onDisconnect = null;
      this.notify = () => {};
    }
    return thread;
  }

  close(error = new Error('Codex connection closed')) {
    if (this.exit) return;
    this.exit = error;
    for (const { reject, timer } of this.pending.values()) { clearTimeout(timer); reject(error); }
    this.pending.clear();
    this.onDisconnect?.(error);
    this.process.kill();
  }
}

export function profilePath(label) {
  return join(process.env.LOCALAPPDATA || process.env.HOME || '.', 'Swarm', `codex-${label}`);
}
