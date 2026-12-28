const secret=location.hash.slice(1),$=s=>document.querySelector(s),area=$('section'),notice=$('small');
let zh=localStorage.lang==='zh'||(!localStorage.lang&&navigator.language.startsWith('zh')),page='accounts',accounts=[],version=0;
const t=(cn,en)=>zh?cn:en;
function make(el,tag,text,cls){
 const node=document.createElement(tag);if(text!=null)node.textContent=text;if(cls)node.className=cls;el.appendChild(node);return node;
}
function button(el,text,fn,cls){
 const b=make(el,'button',text,cls);
 b.onclick=async()=>{b.disabled=true;notice.textContent='';try{await fn()}catch(e){notice.textContent=e.message}finally{b.disabled=false}};
 return b;
}
async function call(op,input={}){
 const res=await fetch('/call',{method:'POST',headers:{Authorization:'Bearer '+secret},body:JSON.stringify({...input,op})});
 const data=await res.json();if(!res.ok)throw Error(data.error);return data;
}
function heading(label){$('h1').textContent=label}
function wait(){notice.textContent=t('读取中…','Loading…')}
async function openChat(id,session,created){
 const ticket=++version;wait();
 const data=created||await call('read',{id,thread:session.id});
 if(ticket!==version)return;
 area.replaceChildren();notice.textContent='';heading(session.title);
 const form=make(area,'article'),chat=make(form,'div',null,'chat');
 for(const item of data.messages)make(chat,'p',item.text);
 chat.scrollTop=chat.scrollHeight;
 make(form,'small',session.cwd);
 const goal=make(form,'textarea');goal.placeholder=t('这次想完成什么？','What would you like to build?');
 const crew=make(form,'fieldset',null,'crew');
 make(crew,'legend',t('协作成员','Workers'));
 make(crew,'small',t('按任务量自动分工，可调整各成员的并行上限。','Set each worker’s concurrency limit. Work is assigned automatically.'));
 const slots={};
 for(const a of accounts){
   const row=make(crew,'div',null,'worker');
   const n=make(row,'input');n.type='checkbox';n.checked=a.id===id;n.setAttribute('aria-label',a.name);
   make(row,'span',a.name);
   make(row,'small',a.kind);
   const cap=make(row,'select');cap.setAttribute('aria-label',a.name+t(' 并行数量',' concurrency'));
   for(let k=1;k<=8;k++)make(cap,'option',k+t(' 个 Agent',k===1?' agent':' agents')).value=k;
   cap.value='4';cap.disabled=!n.checked;n.onchange=()=>{cap.disabled=!n.checked};
   row.onclick=e=>{if(!e.target.closest('input,select'))n.click()};
   slots[a.id]={n,cap};
 }
 make(form,'small',t('勾选模型 API 后，MergeBees 会把任务和分给它的文件发过去。','If you pick a model API, MergeBees sends it the task and its assigned files.'));
 button(form,t('开始协作','Start task'),async()=>{
  const pool=Object.fromEntries(Object.entries(slots).filter(([,s])=>s.n.checked).map(([k,s])=>[k,Number(s.cap.value)]));
  await call('start',{id,thread:session.id,text:goal.value,pool});await show('tasks');
 },'primary');
}
function newChat(account,workspace){
 const ticket=++version;
 area.replaceChildren();heading(t('新建会话','New chat'));notice.textContent='';
 const form=make(area,'article',null,'new-chat');
 const label=make(form,'label',t('项目目录','Git repository'));
 const path=make(label,'input');path.value=workspace||'';path.required=true;
 const message=make(form,'textarea');message.placeholder=t('和 Codex 一起工作','Work with Codex');
 button(form,t('发送','Send'),async()=>{
   if(!path.value.trim()||!message.value.trim())throw Error(t('请填写项目目录和消息。','Enter the repository and a message.'));
   wait();
   const cwd=path.value.trim(), text=message.value.trim();
   const data=await call('new',{id:account.id,cwd,text});
   if(ticket===version)await openChat(account.id,{id:data.thread,title:text.slice(0,60),cwd},data);
 },'primary');
}
async function sessions(a){
 const ticket=++version;wait();const list=await call('sessions',{id:a.id});
 if(ticket!==version)return;area.replaceChildren();heading(a.name);notice.textContent='';
 button(area,t('＋ 新建会话','＋ New chat'),()=>newChat(a,list[0]?.cwd),'primary');
 for(const item of list)button(area,item.title,()=>openChat(a.id,item),'list');
 if(!list.length)notice.textContent=t('暂无对话','No conversations yet');
}
function card(a){
 const c=make(area,'article',null,'card');make(c,'h3',a.name);make(c,'small',a.kind);
 for(const l of a.limits){const pct=Math.max(0,100-l.used);make(c,'div',l.minutes/60+'h · '+pct+'% '+t('剩余','left'));const bar=make(c,'progress');bar.max=100;bar.value=pct;}
 if(a.kind==='codex')button(c,t('历史对话  ↗','Chats  ↗'),()=>sessions(a),'list');
}
async function show(next){
 const ticket=++version;page=next;area.replaceChildren();wait();
 const names={accounts:t('账号','Accounts'),tasks:t('协作任务','Tasks')};
 document.title=$('#brand').textContent=t('MergeBees（开工蜂）','MergeBees');
 heading(names[page]);$('nav').replaceChildren();
 for(const [key,label] of Object.entries(names))button($('nav'),label,()=>show(key)).setAttribute('aria-current',String(key===page));
 $('#lang').textContent=zh?'English':'简体中文';$('#reload').textContent=t('刷新','Refresh');
 if(next==='accounts'||!accounts.length){const found=await call('scan');if(ticket!==version)return;accounts=found}
 if(next==='accounts'){
   accounts.forEach(card);
   notice.textContent=accounts.length?t('挑个工作区，接着聊。','Pick a workspace and pick up where you left off.'):t('先在终端运行 codex login，再回来点刷新。','Run codex login in Terminal, then refresh here.');
   return;
 }
 const groups=await call('state');if(ticket!==version)return;
 notice.textContent=groups.length?'':t('还没开工。先去账号里挑一条对话。','Nothing in flight yet. Pick a chat under Accounts to get started.');
 for(const group of groups){
   const c=make(area,'article');make(c,'h3',group.project.title);
   const jobs=Object.values(group.tasks);
   const prog=make(c,'progress');prog.max=jobs.length||1;prog.value=jobs.filter(j=>j.status==='done').length;
   for(const j of jobs){
    const run=group.runs[j.history.at(-1)],row=make(c,'div',null,'row');
    make(row,'label',j.title,j.status);make(row,'small',(run?.activity||j.status)+' · '+(run?.model||j.target||''));
    row.title=j.brief;
   }
   if(group.project.bindings?.[group.project.manager]){
     const field=make(c,'textarea');field.placeholder=t('补充需求','Update this task');
     button(c,t('发送','Send'),async()=>{await call('update',{workspace:group.id,id:group.project.manager,text:field.value});field.value='';notice.textContent=t('已发送','Sent')});
   }
 }
}
function refresh(){show(page).catch(e=>notice.textContent=e.message)}
function paintTheme(){
 const theme=localStorage.theme||'system';
 document.body.dataset.theme=theme;
 const toggle=$('#theme');
 toggle.textContent=theme==='dark'?'☾':theme==='light'?'☀':'◐';
 toggle.title=t('外观 · '+({system:'跟随系统',light:'浅色',dark:'深色'}[theme]),'Appearance · '+theme);
 toggle.setAttribute('aria-label',toggle.title);
}
$('#lang').onclick=()=>{zh=!zh;localStorage.lang=zh?'zh':'en';refresh()};
$('#theme').onclick=()=>{
 const themes=['system','light','dark'];
 localStorage.theme=themes[(themes.indexOf(document.body.dataset.theme)+1)%themes.length];
 paintTheme();
};
$('#reload').onclick=refresh;paintTheme();refresh();
