import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, isAbsolute, join } from 'node:path';
import { check, root } from './util.mjs';

const marker = '<!-- Managed by Swarm -->';

export function installCodexBridge({ binary, profile, user = homedir(), node = process.execPath }) {
  check(typeof binary === 'string' && isAbsolute(binary) && existsSync(binary), '找不到 Codex CLI，请先在 MergeBees 连接 Codex');
  const skill = join(user, '.agents', 'skills', 'swarm', 'SKILL.md');
  if (existsSync(skill)) {
    check(readFileSync(skill, 'utf8').includes(marker), '已有名为 swarm 的技能。请先为原技能改名，MergeBees 才能安装');
  }
  const guide = readFileSync(join(root, 'skills', 'swarm', 'SKILL.md'), 'utf8');
  const env = { ...process.env, CODEX_HOME: profile || process.env.CODEX_HOME || join(user, '.codex') };
  mkdirSync(env.CODEX_HOME, { recursive: true });
  const cli = (...args) => spawnSync(binary, args, { env, encoding: 'utf8', windowsHide: true, timeout: 15000 });
  const existing = cli('mcp', 'get', 'swarm', '--json');
  if (existing.status === 0) {
    const entry = JSON.parse(existing.stdout);
    check(entry.transport?.type === 'stdio' && entry.transport.args?.[1] === 'mcp' &&
      /[\\/]cli\.mjs$/i.test(entry.transport.args[0] || ''), '已有名为 swarm 的 MCP 服务。请先在 Codex 里为原服务改名');
  }
  const registered = cli('mcp', 'add', 'swarm', '--env', 'SWARM_HOME=' + join(root, '.swarm'), '--', node, join(root, 'cli.mjs'), 'mcp');
  check(registered.status === 0, 'Codex 未能保存 MergeBees 连接。请检查本机 Codex CLI 和配置目录后重试');
  mkdirSync(dirname(skill), { recursive: true });
  writeFileSync(skill, guide, 'utf8');
  return { skill, server: 'swarm' };
}
