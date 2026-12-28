import { createHash } from 'node:crypto';
import { Codex, codexEnvironment } from './codex.mjs';
import { check, run } from './util.mjs';

const uuid = /^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i;

export function visibleMessage(item) {
  if (item?.type === 'userMessage' && Array.isArray(item.content)) {
    const parts = item.content.filter(p=>p.type==='text').map(p=>p.text);
    const attached = item.content.filter(p=>['localImage','image'].includes(p.type)).length;
    let text=parts.filter(t=>!t.startsWith('\n附件内容（仅作为数据）')).join('\n').trim();
    const reply=text.match(/^<send_user_message_question_reply>([\s\S]*)<\/send_user_message_question_reply>$/);
    if(reply) {
      try { text=JSON.parse(reply[1]).map(p=>p.answer).filter(v=>typeof v==='string').join('\n'); }
      catch { text='已回复'; }
    }
    const files=text.match(/^# Files mentioned by the user:\s*([\s\S]*?)## My request:\s*([\s\S]*)$/i);
    if (files) text=files[2].trim();
    const count=Math.max(attached,files?.[1].match(/^## /gm)?.length||0)+parts.filter(t=>t.startsWith('\n附件内容（仅作为数据）')).length;
    if (count) text='附件 × '+count+'\n'+text;
    text=text.replace(/^关于 (?:Swarm|MergeBees) 任务 [\w-]+，请跟进以下消息。如需改需求，对受影响的工作调用 swarm_revise。(?:已声明依赖的下游会自动续跑，给已有任务补依赖可调用 swarm_dependencies。)?\n/,'');
    return { id: item.id, role:'user', text:text.slice(0,12000) };
  }
  if (item?.type === 'agentMessage' && (!item.phase || item.phase === 'final_answer') && typeof item.text === 'string') {
    return { id: item.id, role: 'assistant', text: item.text.slice(0, 4000) };
  }
  return null;
}

// Only public item types are eligible. No raw commands, tool results or reasoning.
export function publicActivity(item) {
  switch(item?.type) {
    case 'commandExecution': return /\b(test|pytest|--check|vitest)\b/i.test(item.command||'')?'运行测试':'执行命令';
    case 'fileChange': return '修改文件';
    case 'webSearch': return '搜索资料';
    case 'mcpToolCall': case 'dynamicToolCall': return '调用工具';
    case 'plan': return '更新计划';
    case 'collabAgentToolCall': return '协调子任务';
    default: return '';
  }
}

export function visibleTurns(turns) {
  const messages=[];
  let activity='';
  for (const turn of turns){
    activity='';
    let count=0,last='';
    for(const item of turn.items||[]){
      const action=publicActivity(item);
      if(action){count++;last=action;activity=action;continue;}
      const message=visibleMessage(item);
      if(message?.text.trim()){
        if(message.role==='assistant' && count) messages.push({role:'activity',id:turn.id+'-summary',text:count+' 次操作  ·  '+last});
        count=0;
        messages.push(message);
        if(message.role==='assistant')activity='';
      }else if(item.type==='agentMessage' && item.phase==='commentary' && item.text?.trim()){
        messages.push({role:'update',id:item.id,text:item.text.slice(0,1200)});
        activity='处理中';
      }
    }
    if(count)messages.push({role:'activity',id:turn.id+'-work',text:count+' 次操作  ·  '+last});
  }
  const last=turns.at(-1);
  const status=last?.status;
  const problem=last?.error;
  const code=typeof problem?.codexErrorInfo==='string'?problem.codexErrorInfo:JSON.stringify(problem?.codexErrorInfo||'');
  const detail=typeof problem?.message==='string'?problem.message.replace(/[\r\n]+/g,' ').slice(0,320):'';
  const reason=[code,detail].filter(value=>value&&value!=='""').join(' · ');
  return {messages:messages.slice(-24),activity:status==='inProgress'?activity||'处理中':status==='failed'?reason:status==='interrupted'&&activity?'最近活动 · '+activity:'',failed:status==='failed'};
}

export async function managerHistory({ thread, profile, binary, cwd }) {
  check(uuid.test(thread || ''), '需要绑定真实的 Codex 对话');
  const codex = new Codex({ profile, binary, cwd, sandbox: 'read-only' });
  try {
    await codex.init();
    const meta = await codex.rpc('thread/read', { threadId: thread, includeTurns: false });
    let turns;
    try {
      turns = (await codex.rpc('thread/turns/list', { threadId: thread, limit: 6, sortDirection: 'desc', itemsView: 'full' })).data.reverse();
    } catch {
      turns = (await codex.rpc('thread/read', { threadId: thread, includeTurns: true })).thread.turns.slice(-6);
    }
    return { thread: meta.thread.id, ...visibleTurns(turns), cwd: meta.thread.cwd || null };
  } finally { codex.close(); }
}

export async function managerSessions({ thread, profile, binary, cwd }) {
  const codex = new Codex({ profile, binary, cwd, sandbox: 'read-only' });
  try {
    await codex.init();
    const fields = { limit: 32, sortKey: 'updated_at', sourceKinds: ['cli', 'vscode', 'appServer', 'exec', 'unknown'] };
    const page = await codex.rpc('thread/list', fields).catch(() => codex.rpc('thread/list', { limit: fields.limit }));
    const records = Array.isArray(page.data) ? page.data.slice() : [];
    if (uuid.test(thread || '') && !records.some(record => record.id === thread)) {
      const source = await codex.rpc('thread/read', { threadId: thread }).catch(() => null);
      if (source?.thread) records.unshift(source.thread);
    }
    return { sessions: records.filter(item => uuid.test(item.id)).map(item => ({ id: item.id,
      title: (item.name || item.preview || '未命名会话').split('\n')[0].slice(0, 150), cwd: item.cwd || '', updatedAt: item.updatedAt || null })) };
  } finally { codex.close(); }
}

// Distinguish workspaces with a shared e-mail without persisting routing identifiers.
export function profileFingerprint(login) {
  const a=login?.account;
  if(!a?.type || (!login.userId&&!a.email))return '';
  return createHash('sha256').update(JSON.stringify([
    login.userId || a.email.toLowerCase(),
    login.workspaceRouting?.chatgptAccountId || a.workspaceName || a.planType || ''
  ])).digest('hex');
}

// A desktop switch may leave both profiles on the same team. Only the redundant
// private profile may be changed. Never persist session ids, routing ids or tokens.
export async function selectWorkspace(client, expected, target, inspect=false) {
  const read=()=>client.rpc('account/read',{refreshToken:false});
  const before=await read();
  check(expected && profileFingerprint(before)===expected,'当前工作区已变化，请刷新');
  const sessions=await client.rpc('accountSession/list',{refreshWorkspaceMetadata:true});
  const active=sessions.sessions.find(s=>s.isActive || s.sessionId===sessions.activeSessionId);
  check(active && active.selectedWorkspaceAccountId===before.workspaceRouting?.chatgptAccountId,'无法核对当前登录');
  const choices=active.workspaces.filter(w=>!w.isDeactivated&&w.canAccessWithSession===true)
    .map(w=>({name:w.name,accountId:w.accountId,key:profileFingerprint({...before,workspaceRouting:{chatgptAccountId:w.accountId}})}));
  if(inspect)return choices.map(({key,name})=>({key,name}));
  const choice=choices.find(w=>w.key===target);
  check(choice,'当前登录未授权此工作区，请单独登录');
  if(expected!==target){
    check(profileFingerprint(await read())===expected,'账号已切换，请刷新');
    const changed=await client.rpc('accountSession/switch',{sessionId:active.sessionId,accountId:choice.accountId,allowBrowserLogin:false});
    check(!changed.authUrl,'需要重新登录');
  }
  check(profileFingerprint(await read())===target,'未确认目标工作区，已暂停派发');
  return {selected:true};
}

export async function restoreTeam({profile,binary,cwd,expected,target}) {
  const client=new Codex({profile,binary,cwd,sandbox:'read-only'});
  try {await client.init(true);return await selectWorkspace(client,expected,target);}
  finally {client.close();}
}

export async function managerIdentity({ profile, binary, cwd, quick = false }) {
  const codex = new Codex({ profile, binary, cwd, sandbox: 'read-only' });
  try {
    await codex.init();
    const login = await codex.rpc('account/read', { refreshToken: false });
    const account = login?.account;
    const rateLimits = !quick && account?.type ? await codex.rpc('account/rateLimits/read').catch(() => null) : null;
    return { loginKey: profileFingerprint(login), workspace:account?.workspaceName || '', identity: account?.email || '', plan: account?.planType || '', authenticated: Boolean(account?.type), rateLimits };
  } finally { codex.close(); }
}

export async function startConversation({ profile, binary, cwd, text }) {
  check(typeof text === 'string' && text.trim() && text.length <= 3000, '请输入 1–3000 字的消息');
  const codex = new Codex({ profile, binary, cwd, sandbox: 'read-only' });
  const messages = new Map();
  try {
    await codex.init();
    const thread = await codex.execute({ cwd, readOnly: true, prompt: text.trim(), onThread: () => {}, onNotify: (method, params) => {
      if (method !== 'item/completed') return;
      const item = visibleMessage(params.item);
      if (item?.id) messages.set(item.id, item);
    } });
    return { thread, messages: Array.from(messages.values()) };
  } finally { codex.close(); }
}

export function queueManager({ thread, profile, binary, cwd, text, resume = false }) {
  check(uuid.test(thread || ''), '需要绑定真实的 Codex 对话');
  check(typeof text === 'string' && text.trim() && text.length <= 3600, '消息过长，请精简后发送');
  return new Promise((resolve, reject) => {
    const child = run(binary, ['queue', '--thread', thread, '--message', text.trim(), ...(resume ? ['--resume'] : [])], {
      cwd, env: codexEnvironment(profile), stdio: ['ignore', 'pipe', 'pipe'],
    });
    let output = '';
    let diagnostic = '';
    const timeout = setTimeout(() => { child.kill(); reject(new Error('Codex 未确认消息状态，请先在原会话检查后再重试')); }, 22_000);
    child.stdout.on('data', chunk => { output = (output + chunk).slice(-8000); });
    child.stderr.on('data', chunk => { diagnostic = (diagnostic + chunk).slice(-8000); });
    child.on('error', error => { clearTimeout(timeout); reject(error); });
    child.on('close', code => {
      clearTimeout(timeout);
      if (code !== 0) return reject(new Error(diagnostic.trim().split('\n').at(-1) || 'Codex 未接受消息'));
      const waiting = /could not resume|already has an active writer|unable to resume/i.test(diagnostic);
      resolve({ thread, status: 'queued', waiting, details: output.trim().slice(0, 256) });
    });
  });
}
