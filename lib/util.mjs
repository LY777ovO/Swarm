import { spawn, spawnSync } from 'node:child_process';
import { randomBytes, timingSafeEqual } from 'node:crypto';
import { mkdirSync, writeFileSync, readFileSync, existsSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export const root = fileURLToPath(new URL('../', import.meta.url));
export const home = resolve(process.env.SWARM_HOME || join(root, '.swarm'));
export const token = () => randomBytes(24).toString('hex');
export const sha = /^[a-f0-9]{40}$/;
export const slug = /^[a-z0-9][a-z0-9-]{0,39}$/;
export function check(condition, message, status = 400) {
  if (!condition) throw Object.assign(new Error(message), { status });
}
export function same(a, b) {
  return typeof a === 'string' && typeof b === 'string' && a.length === b.length &&
    timingSafeEqual(Buffer.from(a), Buffer.from(b));
}
export function options(args) {
  check(args.length % 2 === 0, 'Options require a flag and a value');
  const result = {};
  for (let i = 0; i < args.length; i += 2) {
    check(args[i].startsWith('--'), `Unexpected option ${args[i]}`);
    result[args[i].slice(2)] = args[i + 1];
  }
  return result;
}
export function git(cwd, ...args) {
  const directory = resolve(cwd);
  const env = { ...process.env, GIT_TERMINAL_PROMPT: '0' };
  for (const k of Object.keys(env)) if (/^(?:OPENAI|DEEPSEEK|SWARM)_API_KEY$/i.test(k)) delete env[k];
  const result = spawnSync('git', [
    '-c', `safe.directory=${directory.replaceAll('\\', '/')}`,
    '-c', 'user.name=Swarm', '-c', 'user.email=swarm@localhost', ...args,
  ], {
    cwd: directory, encoding: 'utf8', windowsHide: true, maxBuffer: 8 * 1024 * 1024,
      env,
  });
  if (result.error || result.status !== 0) throw new Error(result.error?.message || result.stderr.trim() || result.stdout.trim());
  return result.stdout.trim();
}
export function run(program, args, opts = {}) {
  return spawn(program, args, { windowsHide: true, ...opts });
}
export function save(path, value) {
  writeFileSync(path, JSON.stringify(value, null, 2), { mode: 0o600 });
}
export function credentials() {
  mkdirSync(home, { recursive: true });
  const path = join(home, 'access.json');
  if (!existsSync(path)) save(path, { admin: token(), local: token(), view: token() });
  return JSON.parse(readFileSync(path, 'utf8'));
}
export const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
export async function request(url, key, path, data, headers = {}) {
  const res = await fetch(new URL(path, url), {
    method: data === undefined ? 'GET' : 'POST',
    headers: { Authorization: `Bearer ${key}`, 'Content-Type': 'application/json', ...headers },
    body: data === undefined ? undefined : JSON.stringify(data),
    signal: AbortSignal.timeout(45_000),
  });
  if (!res.ok) throw new Error((await res.json().catch(() => ({}))).error || `HTTP ${res.status}`);
  return res.headers.get('Content-Type')?.startsWith('application/json') ? res.json() : Buffer.from(await res.arrayBuffer());
}
