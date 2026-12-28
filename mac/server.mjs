import {createServer} from 'node:http';
import {join,isAbsolute} from 'node:path';
import {homedir} from 'node:os';
import {readFileSync,mkdirSync,readdirSync,existsSync} from 'node:fs';
import {once} from 'node:events';
import {spawn} from 'node:child_process';
import {randomBytes} from 'node:crypto';
import {fileURLToPath} from 'node:url';
const root=fileURLToPath(new URL('../',import.meta.url));
const data=process.env.SWARM_HOME=process.env.SWARM_HOME||join(homedir(),'Library','Application Support','Swarm');
process.umask(0o077);
const {startHub,normalizeLimits}=await import('../lib/hub.mjs');
const {credentials,request,check,git}=await import('../lib/util.mjs');
const {managerIdentity,managerSessions,managerHistory,queueManager,startConversation}=await import('../lib/manager.mjs');
const {checkClient}=await import('../lib/clients.mjs');
const hub=startHub({port:process.env.SWARM_MAC_PORT||4381});
await once(hub,'listening');
const api='http://127.0.0.1:'+hub.address().port;
const admin=(p,v)=>request(api,credentials().admin,p,v);
const binary='codex';
const children=new Map();
const accounts=new Map();
const drivers=['claude','cursor','trae','agy','openai','deepseek','compatible'];
function extraClients(){
 const file=join(data,'clients.json');
 if(!existsSync(file))return [];
 const entries=JSON.parse(readFileSync(file,'utf8'));
 check(Array.isArray(entries)&&entries.length<=32,'Invalid clients.json');
 const ids=new Set();
 return entries.map(({id,kind,label,executable,configDir,keyEnv,model,base})=>{
   check(typeof id==='string'&&/^[a-z0-9-]{1,15}$/.test(id)&&!ids.has(id)&&drivers.includes(kind),'Invalid client profile');
   ids.add(id);
   const settings={};
   if(['openai','deepseek','compatible'].includes(kind)){
     const key=kind==='compatible'?'SWARM_API_KEY':kind.toUpperCase()+'_API_KEY';
     const local=kind==='compatible'&&typeof base==='string'&&/^https?:\/\/(?:127\.0\.0\.1|localhost|\[::1\])(?=[:/]|$)/i.test(base);
     check((local||/^SWARM_KEY_[A-Z0-9_]+$/.test(keyEnv))&&typeof model==='string'&&model,'Missing API key variable or model');
     if(!local&&!process.env[keyEnv])return null;
     if(process.env[keyEnv])settings[key]=process.env[keyEnv];
     settings['SWARM_'+kind.toUpperCase()+'_MODEL']=model;
     if(kind==='compatible')settings.SWARM_API_BASE=base;
   }else{
     check(typeof executable==='string'&&isAbsolute(executable),'Expected an absolute CLI path');
     settings.SWARM_CLIENT_EXECUTABLE=executable;
     if(kind==='claude'&&configDir&&isAbsolute(configDir))settings.SWARM_CLAUDE_DIR=configDir;
   }
   return {id:'extra-'+id,kind,label,settings};
 }).filter(Boolean);
}
const profiles=join(data,'profiles');
mkdirSync(profiles,{recursive:true});
const profileRoots=()=>[['manager',join(homedir(),'.codex')],...readdirSync(profiles,{withFileTypes:true}).filter(f=>f.isDirectory()&&/^[a-z0-9-]{1,24}$/.test(f.name)).map(f=>['mac-'+f.name,join(profiles,f.name)])];
const opts=profile=>({profile,cwd:root,binary});
let scanning;
async function scan(){
 const state=await admin('/api/state');
 const next=new Map();
 for(const [id,path] of profileRoots()){
   const profile=opts(path);
   const a=await managerIdentity(profile).catch(()=>null);
   if(!a?.authenticated||!a.loginKey||Array.from(next.values()).some(v=>v.loginKey===a.loginKey))continue;
   const name=a.workspace||a.identity||id;
   if(id!=='manager'&&!state.roster.agents[id])await admin('/api/roster',{action:'add',kind:'agents',id,device:'local',driver:'codex',profile:id.slice(4),label:name.slice(0,55)});
   next.set(id,{profile,loginKey:a.loginKey,id,name,kind:'codex',limits:normalizeLimits(a.rateLimits)});
 }
 for(const {id,kind,label,settings} of [...drivers.map(kind=>({kind,id:'service-'+kind})),...extraClients()]){
   const info=await checkClient(kind,root,settings);
   if(!info.authenticated)continue;
   if([...next.values()].some(a=>a.kind===kind&&!info.configured&&(!a.loginKey||!info.loginKey||a.loginKey===info.loginKey)))continue;
   check(!state.roster.agents[id]||state.roster.agents[id].driver===kind,'Use a distinct profile ID for each client');
   const name=label||info.identity||kind;
   if(!state.roster.agents[id])await admin('/api/roster',{action:'add',kind:'agents',id,device:'local',driver:kind,profile:id,label:name});
   next.set(id,{id,name,kind,settings,loginKey:info.loginKey,limits:[]});
 }
 accounts.clear();
 for(const [key,value] of next)accounts.set(key,value);
 return [...next.values()].map(({id,name,kind,limits})=>({id,name,kind,limits}));
}
async function verify(entry){
 check(entry?.profile,'Choose a Codex workspace');
 const live=await managerIdentity({...entry.profile,quick:true});
 check(live.loginKey && live.loginKey===entry.loginKey,'Workspace changed. Refresh accounts.');
 return entry.profile;
}
async function launch(slot,a){
 if(children.has(slot))return;
 const {key}=await admin('/api/worker-key',{id:slot});
 const keyfile=join(data,slot+'.key');
 const {writeFileSync}=await import('node:fs');
 writeFileSync(keyfile,key,{mode:0o600});
 const args=[join(root,'cli.mjs'),'worker','--id',slot,'--url',api,'--driver',a.kind,'--key-file',keyfile];
 if(a.profile)args.push('--codex-home',a.profile.profile);
 const env={...process.env};
 for(const k of Object.keys(env))if(k.startsWith('SWARM_KEY_')||a.settings&&/^(OPENAI_API_KEY|DEEPSEEK_API_KEY|SWARM_API_KEY|SWARM_API_BASE|SWARM_CLIENT_EXECUTABLE|SWARM_CLAUDE_DIR)$/.test(k))delete env[k];
 const proc=spawn(process.execPath,args,{cwd:root,stdio:'ignore',env:{...env,...a.settings}});
 children.set(slot,proc);proc.once('exit',()=>children.delete(slot));
}
const quote=s=>"'"+s.replaceAll("'","'\\''")+"'";
async function operation(input){
 const {op,id,thread}=input;
 const a=accounts.get(id);
 if(op==='scan')return scanning??=scan().finally(()=>{scanning=null});
 if(op==='state')return (await admin('/api/state')).swarmTasks;
 if(op==='sessions')return (await managerSessions(await verify(a))).sessions;
 if(op==='read')return managerHistory({...await verify(a),thread});
 if(op==='new'){
   const lead=await verify(a);
   check(typeof input.cwd==='string'&&isAbsolute(input.cwd),'Enter an absolute Git repository path');
   git(input.cwd,'rev-parse','--verify','HEAD');
   return startConversation({...lead,cwd:input.cwd,text:input.text});
 }
 if(op==='update'){
   const project=(await admin('/api/state')).swarmTasks.find(g=>g.id===input.workspace)?.project;
   check(project&&project.bindings?.[project.manager]===a?.loginKey,'Select the original workspace');
   return queueManager({...await verify(a),thread:project.thread,resume:true,text:'Swarm '+input.workspace+' · '+input.text});
 }
 if(op==='start'){
   const lead=await verify(a);
   const current=(await managerSessions({...lead,thread})).sessions.find(t=>t.id===thread);
   check(current&&current.cwd,'Select an existing project conversation');
   const pool={},bindings={[id]:a.loginKey},selected=[];
   for(const [key,n] of Object.entries(input.pool)){
     if(n===0)continue;
     check(Number.isInteger(n)&&n>0&&n<=8,'Invalid concurrency');
     const worker=accounts.get(key),slot=key==='manager'?'local-main':key;
     check(worker,'Unknown workspace');
     if(worker.profile)await verify(worker);
     if(worker.loginKey)bindings[slot]=worker.loginKey;
     if(slot==='local-main')await admin('/api/primary-worker',{});
     pool[slot]=n;selected.push([slot,worker]);
   }
   const goal=input.text.trim();
   check(goal.length>0&&goal.length<=2000,'Enter a goal (1–2000)');
   const result=await admin('/api/swarm-create',{title:goal.slice(0,68),cwd:current.cwd,thread,manager:id,pool,bindings,requirement:goal});
   for(const pair of selected)await launch(...pair);
   const cli='SWARM_HOME='+quote(data)+' '+quote(process.execPath)+' '+quote(join(root,'cli.mjs'));
   const crew=selected.map(([slot,worker])=>slot+' ('+worker.kind+', max '+pool[slot]+' agents)').join(', ');
   await queueManager({...lead,thread,resume:true,text:'Swarm '+result.id+' · '+goal+'\nSplit into non-overlapping code changes. Available workers: '+crew+'. Run '+cli+' swarm-plan --workspace '+result.id+' --file <plan.json> with JSON {"tasks":[{"id":"slug","title":"...","brief":"...","scope":["src/"]}]}. Optionally specify worker or let Swarm choose by load. Set effort to low for routine Codex tasks and medium or high when warranted. Check status, integrate --workspace '+result.id+' and verify.'});
   return {id:result.id};
 }
 throw Error('Unexpected operation');
}
const token=randomBytes(32).toString('hex');
const files=new Map([['/','mac/index.html'],['/app.js','mac/app.js'],['/style.css','mac/style.css'],['/logo.svg','docs/media/logo.svg']]);
const shell=createServer(async(req,res)=>{
 try{
  check(req.headers.host==='127.0.0.1:'+shell.address().port,'Invalid host');
  res.setHeader('Cache-Control','no-store');
  res.setHeader('Content-Security-Policy',"default-src 'self'; frame-ancestors 'none'; object-src 'none'; base-uri 'none'");
  if(req.method==='GET'&&files.has(req.url)){
    const file=files.get(req.url);
    res.setHeader('Content-Type',({'js':'text/javascript','css':'text/css','svg':'image/svg+xml','html':'text/html'})[file.split('.').pop()]+'; charset=utf-8');
    return res.end(readFileSync(join(root,file)));
  }
  check(req.url==='/call'&&req.method==='POST'&&req.headers.authorization==='Bearer '+token,'Unauthorized',401);
  let raw='';req.setEncoding('utf8');
  for await(const chunk of req){raw+=chunk;check(raw.length<20000,'Request too large');}
  const result=await operation(JSON.parse(raw));
  res.setHeader('Content-Type','application/json');res.end(JSON.stringify(result));
 }catch(e){res.writeHead(e.status||400);res.end(JSON.stringify({error:e.message.slice(0,280)}));}
});
shell.listen(0,'127.0.0.1');await once(shell,'listening');
process.stdout.write('http://127.0.0.1:'+shell.address().port+'/#'+token+'\n');
function finish(){for(const p of children.values())p.kill();shell.close();hub.close();process.exit(0);}
process.on('SIGTERM',finish);
const pid=process.ppid;setInterval(()=>{if(process.ppid!==pid)finish()},2000).unref();
