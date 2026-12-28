import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { visibleMessage } from '../lib/manager.mjs';
import { attach, board, claim, openState, queue, revise, settle, setRoster } from '../lib/state.mjs';

test('end-to-end task transitions preserve a checkpoint without accepting a stale deliverable', () => {
  const directory = mkdtempSync(join(tmpdir(), 'swarm-state-'));
  const db = openState(join(directory, 'state.sqlite'));
  try {
    db.mutate(state => attach(state, { thread: 'existing-thread', account: 'A', requirement: 'Initial', base: 'base', tasks: [
      { id: 'backend', brief: 'API', scope: ['server.mjs'] }, { id: 'frontend', brief: 'UI', scope: ['public/'] },
    ] }));
    db.mutate(state => queue(state, 'backend', 'pc-2'));
    db.mutate(state => queue(state, 'frontend', 'local-b'));
    assert.equal(db.mutate(state => claim(state, 'pc-2', () => true, 'backend-v1')).job.task, 'backend');
    assert.equal(db.mutate(state => claim(state, 'local-b', () => true, 'frontend-v1')).job.task, 'frontend');
    db.mutate(state => revise(state, { change: 'Retry only the failed page', acceptance: 'retry', updates: [{ id: 'backend', brief: 'Retry API' }] }));
    assert.equal(db.mutate(state => claim(state, 'pc-2', () => true, 'too-early')).job, null);
    assert.equal(db.mutate(state => settle(state, state.runs['backend-v1'], { head: 'intermediate' })).status, 'superseded');
    assert.equal(db.read().tasks.backend.head, null);
    assert.equal(db.read().tasks.frontend.revision, 1);
    const next = db.mutate(state => claim(state, 'pc-2', () => true, 'backend-v2')).job;
    assert.equal(next.revision, 2);
    assert.equal(next.start, 'intermediate');
    assert.match(next.brief, /Retry API/);
    db.mutate(state => settle(state, state.runs['backend-v2'], { head: 'current' }));
    db.mutate(state => settle(state, state.runs['frontend-v1'], { head: 'ui' }));
    assert.equal(db.read().tasks.backend.head, 'current');
    assert.equal(db.read().tasks.frontend.head, 'ui');
    assert.equal(board(db.read()).metrics.totalTokens, null);
    assert.equal(Object.hasOwn(board(db.read()), 'keys'), false);
  } finally {
    db.close();
    rmSync(directory, { recursive: true, force: true });
  }
});

test('invalid request rolls back the task version and requirement', () => {
  const db = openState(':memory:');
  try {
    db.mutate(state => attach(state, { thread: 'existing-thread', account: 'A', requirement: 'Initial', base: 'base', tasks: [{ id: 'backend', brief: 'API' }] }));
    assert.throws(() => db.mutate(state => revise(state, { change: 'bad', updates: [{ id: 'absent', brief: 'x' }] })), /Unknown task/);
    assert.equal(db.read().project.revision, 1);
  } finally { db.close(); }
});

test('device and agent controls retain jobs when pausing and protect pairing keys', () => {
  const db = openState(':memory:');
  try {
    db.mutate(state => attach(state, { thread: 'existing-thread', account: 'A', requirement: 'Initial', base: 'base', tasks: [{ id: 'backend', brief: 'API' }] }));
    db.mutate(state => setRoster(state, { action: 'add', kind: 'devices', id: 'test-pc', label: 'Test PC' }, 'pc-key'));
    db.mutate(state => setRoster(state, { action: 'add', kind: 'agents', id: 'test-agent', device: 'test-pc', label: 'Extra Codex' }, 'agent-key'));
    db.mutate(state => queue(state, 'backend', 'test-agent'));
    db.mutate(state => setRoster(state, { action: 'disable', kind: 'devices', id: 'test-pc' }));
    assert.throws(() => db.mutate(state => queue(state, 'backend', 'test-agent')), /已停用/);
    const paused = board(db.read());
    assert.equal(paused.tasks.backend.status, 'queued');
    assert.equal(paused.roster.agents['test-agent'].device, 'test-pc');
    assert.equal(paused.roster.devices['test-pc'].enabled, false);
    assert.equal(JSON.stringify(paused).includes('agent-key'), false);
    db.mutate(state => setRoster(state, { action: 'enable', kind: 'devices', id: 'test-pc' }));
    assert.equal(db.mutate(state => queue(state, 'backend', 'test-agent')).target, 'test-agent');
  } finally { db.close(); }
});

test('shared board never contains transcripts and only visible conversation items are accepted', () => {
  assert.equal(visibleMessage({ type: 'reasoning', text: 'internal' }), null);
  assert.equal(visibleMessage({ type: 'agentMessage', phase: 'commentary', text: 'activity' }), null);
  const message = visibleMessage({ id: '1', type: 'agentMessage', phase: 'final_answer', text: 'visible response' });
  const publicState = board({ project: null, runs: { run: { messages: [message] } }, keys: {}, agents: {}, tasks: {} });
  assert.equal(Object.hasOwn(publicState.runs.run, 'messages'), false);
  assert.equal(message.text, 'visible response');
});
