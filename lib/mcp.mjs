import { createInterface } from 'node:readline';
import { credentials, request } from './util.mjs';

const string = { type: 'string' };
const schema = (properties, required = Object.keys(properties)) => ({ type: 'object', properties, required, additionalProperties: false });
const tasks = { type: 'array', items: schema({
  id: string, title: string, brief: string, scope: { type: 'array', items: string },
  dependsOn: { type: 'array', items: string }, worker: string, effort: { type: 'string', enum: ['low', 'medium', 'high'] },
}, ['id', 'title', 'brief', 'scope']) };
const tools = {
  swarm_status: { description: 'Inspect active MergeBees agents, task versions, results and test evidence.', inputSchema: schema({}), path: '/api/state' },
  swarm_workers: { description: 'List selectable MergeBees worker IDs, account display names, computers and whether they are ready. Use this to resolve names in the user request.', inputSchema: schema({}), path: '/api/chat-workers' },
  swarm_attach: { description: 'Bind the selected existing Codex conversation as manager for the OCR sample project.', inputSchema: schema({ thread: string, account: string, requirement: string }, ['thread', 'account']), path: '/api/attach' },
  swarm_start: { description: 'Dispatch from the current Codex chat. Use local-accounts for available local CLI accounts, connected-computers for one CLI per connected computer including this one. Use two-local-codex or two-computers for exactly two. For names, APIs or custom agent limits, use pool with worker IDs from swarm_workers and values 1–8. Omit both for this PC’s default Codex. Only add remote workers or model APIs when the user selected them.', inputSchema: schema({
    thread: string, requestId: string, cwd: string, title: string, requirement: string, tasks, manager: string,
    team: { type: 'string', enum: ['local-accounts','connected-computers','two-local-codex', 'two-computers'] },
    pool: { type: 'object', additionalProperties: { type: 'integer', minimum: 1, maximum: 8 } },
  }, ['thread', 'requestId', 'cwd', 'title', 'requirement', 'tasks']), path: '/api/swarm-start' },
  swarm_plan: { description: 'Add scoped child tasks to the selected workspace. Set dependsOn to producer task IDs when a task needs their code. MergeBees waits for their commits and supplies them to the dependent worker automatically.', inputSchema: schema({ workspace: string, tasks }), path: '/api/swarm-plan' },
  swarm_dependencies: { description: 'Add upstream task IDs to an existing child task. MergeBees keeps the task and its checkpoint and reruns it with the upstream commits.', inputSchema: schema({ workspace: string, task: string, dependsOn: { type: 'array', items: string } }), path: '/api/swarm-dependencies' },
  swarm_dispatch: { description: 'Assign a scoped child task to a MergeBees worker.', inputSchema: schema({ workspace: string, task: string, worker: string }, ['task', 'worker']), path: '/api/dispatch' },
  swarm_revise: { description: 'Apply an approved requirement change. Include directly affected task briefs; declared downstream tasks are requeued automatically when the revised upstream commits are ready.', inputSchema: schema({ workspace: string, change: string, updates: { type: 'array', items: schema({ id: string, brief: string }) }, acceptance: { enum: ['progress', 'retry'] } }, ['change', 'updates']), path: '/api/revise' },
  swarm_integrate: { description: 'Merge the selected task’s latest Git revisions in a private worktree and run its supported acceptance checks.', inputSchema: schema({ workspace: string }, []), path: '/api/integrate' },
};

export function serveMcp(url) {
  const access = credentials();
  const write = message => process.stdout.write(`${JSON.stringify(message)}\n`);
  createInterface({ input: process.stdin }).on('line', async line => {
    let rpc;
    try { rpc = JSON.parse(line); } catch { return; }
    if (rpc.id === undefined) return;
    const reply = result => write({ jsonrpc: '2.0', id: rpc.id, result });
    if (rpc.method === 'initialize') return reply({ protocolVersion: rpc.params?.protocolVersion || '2025-06-18', capabilities: { tools: {} }, serverInfo: { name: 'swarm', version: '0.1.0' } });
    if (rpc.method === 'ping') return reply({});
    if (rpc.method === 'tools/list') return reply({ tools: Object.entries(tools).map(([name, { description, inputSchema }]) => ({ name, description, inputSchema })) });
    if (rpc.method === 'tools/call' && Object.hasOwn(tools, rpc.params?.name)) {
      const entry = tools[rpc.params.name];
      try {
        const input = entry.path === '/api/state' ? undefined : entry.path === '/api/chat-workers' ? {} : rpc.params.arguments || {};
        if (entry.path === '/api/swarm-start' && input.team) await request(url, access.admin, '/api/chat-workers', {});
        const value = await request(url, access.admin, entry.path, input);
        return reply({ content: [{ type: 'text', text: JSON.stringify(value) }] });
      } catch (error) {
        let message = error.message;
        if (error.cause?.code === 'ECONNREFUSED') message = 'MergeBees 主机未启动。打开 MergeBees 后，可在 Codex 对话里重试。';
        else if (message === 'Unknown manager route' && ['/api/chat-workers','/api/swarm-start'].includes(entry.path)) {
          message = 'MergeBees 主机还在运行旧版。请用 0.2.5 或更新的主机再试。';
        }
        return reply({ isError: true, content: [{ type: 'text', text: message }] });
      }
    }
    write({ jsonrpc: '2.0', id: rpc.id, error: { code: -32601, message: 'Unsupported method' } });
  });
}
