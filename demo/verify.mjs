import assert from 'node:assert/strict';
import { createServer } from 'node:net';
import { once } from 'node:events';
import { run, sleep } from '../lib/util.mjs';

export async function verify(worktree, profile) {
  const reservation = createServer().listen(0, '127.0.0.1');
  await once(reservation, 'listening');
  const { port } = reservation.address();
  await new Promise(resolve => reservation.close(resolve));
  const child = run(process.execPath, ['server.mjs'], {
    cwd: worktree, env: { ...process.env, PORT: String(port) }, stdio: ['ignore', 'pipe', 'pipe'],
  });
  let logs = '';
  for (const stream of [child.stdout, child.stderr]) stream.on('data', data => { logs = (logs + data).slice(-4000); });
  const local = `http://127.0.0.1:${port}`;
  const cases = [];
  async function poll(action) {
    for (let attempt = 0; attempt < 60; attempt++) {
      try { const value = await action(); if (value) return value; } catch { /* still starting */ }
      await sleep(100);
    }
    throw new Error('等待应用或页面状态超时');
  }
  async function json(path, method = 'GET', data) {
    const response = await fetch(`${local}${path}`, { method, body: data && JSON.stringify(data), headers: { 'Content-Type': 'application/json' }, signal: AbortSignal.timeout(750) });
    assert.ok(response.ok, `${method} ${path} → ${response.status}`);
    return response.json();
  }
  try {
    const html = await poll(async () => (await fetch(local, { signal: AbortSignal.timeout(750) })).text());
    assert.match(html, /data-page-index/);
    assert.match(html, /localStorage/);
    cases.push('前端包含页面状态和刷新恢复逻辑（静态检查）');
    const job = await json('/api/jobs', 'POST', { pages: [{ text: 'page one' }, { text: 'page two', failOnce: true }] });
    assert.equal(typeof job.id, 'string');
    const url = `/api/jobs/${encodeURIComponent(job.id)}`;
    const completed = await poll(async () => {
      const body = await json(url);
      return body.pages[0]?.status === 'done' && body.pages[1]?.status === 'failed' ? body : null;
    });
    assert.equal(completed.pages[0].text, 'page one');
    cases.push('真实 HTTP 请求验证逐页状态与失败注入');
    if (profile === 'retry') {
      const success = completed.pages[0];
      await json(`${url}/pages/1/retry`, 'POST', {});
      const retried = await poll(async () => {
        const body = await json(url);
        return body.pages[1]?.status === 'done' ? body : null;
      });
      assert.deepEqual(retried.pages[0], success);
      assert.equal(retried.pages[1].text, 'page two');
      assert.match(html, /retry/);
      cases.push('仅重试失败页，已成功页记录保持一致，前端包含重试入口');
    }
    return { ok: true, cases, log: logs };
  } catch (error) {
    return { ok: false, cases, log: `${error.message}\n${logs}` };
  } finally {
    child.kill();
  }
}
