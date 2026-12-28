import { join,delimiter,isAbsolute } from 'node:path';
import { homedir } from 'node:os';
import {createHash} from 'node:crypto';
import {createInterface} from 'node:readline';
import { run, check } from './util.mjs';

import {isApi, apiStatus} from './api-worker.mjs';
import {existsSync,mkdtempSync,readFileSync,readdirSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
export const clients = {
  trae: { name:'TRAE CLI', exe:'traecli', status:['login','status'] },
  deepseek: {name:'DeepSeek'}, openai: {name:'OpenAI'}, compatible: {name:'兼容 API'},
  claude: { name:'Claude Code', exe:'claude', status:['auth','status'] },
  cursor: { name:'Cursor', exe:'cursor-agent', status:['status'] },
  agy: { name:'Antigravity', exe:'agy', status:['login','--status'] }
};

export function localClientCommand(id, settings=process.env, platform=process.platform) {
  const exe=clients[id]?.exe;
  if(!exe)return null;
  if(settings.SWARM_CLIENT_EXECUTABLE)return {exe:settings.SWARM_CLIENT_EXECUTABLE,args:[]};
  if(platform!=='win32')return {exe,args:[]};
  const local=settings.LOCALAPPDATA;
  const home=settings.USERPROFILE||homedir();
  const folders=(settings.PATH||'').split(';').map(p=>p.trim().replace(/^"|"$/g,'')).filter(isAbsolute);
  const candidates=[join(home,'.local','bin',exe+'.exe'),...folders.map(p=>join(p,exe+'.exe'))];
  if(local)candidates.unshift(join(local,'Microsoft','WinGet','Links',exe+'.exe'));
  const installed=candidates.find(p=>existsSync(p));
  if(installed)return {exe:installed,args:[]};
  // Cursor's Windows package exposes shell shims. Invoke its packaged Node entry
  // with argv directly so task text never crosses cmd.exe or PowerShell parsing.
  if(id==='cursor'&&local){
    const versions=join(local,'cursor-agent','versions');
    for(const dir of (existsSync(versions)?readdirSync(versions,{withFileTypes:true}):[])
      .filter(d=>d.isDirectory()&&/^\d{4}\.\d{1,2}\.\d{1,2}-[0-9a-f]+$/i.test(d.name))
      .sort((a,b)=>b.name.localeCompare(a.name,'en',{numeric:true}))){
      const folder=join(versions,dir.name);
      const node=join(folder,'node.exe'),entry=join(folder,'index.js');
      if(existsSync(node)&&existsSync(entry))return {exe:node,args:[entry]};
    }
  }
  return null;
}

function clientEnvironment(id,settings){
  const env={...process.env};
  for(const k of Object.keys(env))if(/^(DEEPSEEK_API_KEY|SWARM_|CODEX_|OPENAI_API_KEY|ANTHROPIC_API_KEY|CURSOR_API_KEY|GEMINI_API_KEY|GOOGLE_API_KEY)/.test(k))delete env[k];
  env.PATH=[env.PATH,join(homedir(),".local","bin")].filter(Boolean).join(delimiter);
  if(id==='claude'&&settings.SWARM_CLAUDE_DIR)env.CLAUDE_CONFIG_DIR=settings.SWARM_CLAUDE_DIR;
  return env;
}

export function claudeAuthorizationUrl(line){
  const match=line.match(/https:\/\/[^\s<>"']+/);
  if(!match)return null;
  try{
    const url=new URL(match[0]);
    const origins=['https://claude.ai','https://console.anthropic.com','https://platform.claude.com'];
    if(origins.includes(url.origin)&&url.pathname==='/oauth/authorize'&&url.search&&!url.username&&!url.password)return url.href;
  }catch{}
  return null;
}

function openWindowsBrowser(url, env){
  const windows=process.env.SystemRoot||'C:\\Windows';
  const shell=join(windows,'System32','WindowsPowerShell','v1.0','powershell.exe');
  const encodedUrl=Buffer.from(url,'utf8').toString('base64');
  const script="$u=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('"+encodedUrl+"')); Start-Process -FilePath $u";
  const encoded=Buffer.from(script,'utf16le').toString('base64');
  const opener=run(shell,['-NoProfile','-NonInteractive','-EncodedCommand',encoded],{env,stdio:'ignore'});
  opener.once('error',()=>process.stderr.write('Open the authorization link shown in this terminal.\n'));
  opener.once('exit',code=>{if(code)process.stderr.write('Open the authorization link shown in this terminal.\n');});
}

export async function loginClient(id,cwd,settings=process.env,useConsole=false){
  const command=localClientCommand(id,settings);
  check(command,'未找到执行组件');
  const args=id==='claude'?['auth','login']:['login'];
  if(id==='claude'&&useConsole)args.push('--console');
  const env=clientEnvironment(id,settings);
  const watchUrl=id==='claude'&&process.platform==='win32';
  const child=run(command.exe,[...command.args,...args],{cwd,env,stdio:watchUrl?['inherit','pipe','pipe']:'inherit'});
  let opened=false;
  if(watchUrl){
    for(const [input, output] of [[child.stdout,process.stdout],[child.stderr,process.stderr]]){
      // Keep the vendor's interactive code prompt visible. The URL only lives in this session.
      input.pipe(output,{end:false});
      createInterface({input,crlfDelay:Infinity}).on('line',line=>{
        if(opened)return;
        const url=claudeAuthorizationUrl(line);
        if(url){opened=true;openWindowsBrowser(url,env);}
      });
    }
  }
  const timeout=setTimeout(()=>child.kill(),240_000);
  function interrupt(){child.kill();}
  process.once('SIGINT',interrupt);
  try{
    await new Promise((resolve,reject)=>{
      child.once('error',reject);
      child.once('close',code=>code===0?resolve():reject(new Error('登录未完成')));
    });
  }finally{
    clearTimeout(timeout);
    process.removeListener('SIGINT',interrupt);
  }
}

export function clientArgs(id, text, thread) {
  check(Object.hasOwn(clients,id), '不支持的客户端');
  check(!thread || /^[\w-]{1,128}$/.test(thread),'无效的会话标识');
  if(id==='trae')return ['exec','--sandbox','workspace-write','--ephemeral','-'];
  const output=['--output-format','json'];
  const resume=thread ? [id==='agy'?'--conversation':'--resume',thread] : [];
  // Keep native CLI permission checks. Never enable unrestricted execution.
  if(id==='claude')return ['-p',...output,'--tools','Read,Edit,Write,Glob,Grep','--permission-mode','acceptEdits',...resume,text];
  if(id==='cursor')return ['--print',...output,...resume,'--',text];
  return ['--mode','accept-edits',...output,...resume,'-p',text];
}

function invoke(id,args,cwd,timeout,stdin,settings=process.env) {
  check(Object.hasOwn(clients,id),'不支持的客户端');
  const command=localClientCommand(id,settings);
  check(command,'未找到执行组件');
  return new Promise((resolve,reject)=>{
    const child=run(command.exe,[...command.args,...args],{cwd,env:clientEnvironment(id,settings),stdio:[stdin?'pipe':'ignore','pipe','pipe']});
    if(stdin){child.stdin.on('error',()=>{});child.stdin.end(stdin);}
    let out='';
    child.stderr.resume();
    child.stdout.setEncoding('utf8');
    child.stdout.on('data',chunk=>{out+=chunk;if(out.length>2000000)child.kill();});
    const timer=setTimeout(()=>child.kill(),timeout);
    child.once('error',err=>{clearTimeout(timer);reject(err);});
    child.once('close',code=>{
      clearTimeout(timer);
      if(code!==0)reject(new Error(clients[id].name+' 请求未完成，请检查原客户端登录和权限'));
      else resolve(out.trim());
    });
  });
}
export function confirmedClient(status){
  if(!status||/not (?:logged|signed) in|not authenticated|unauthenticated|authentication required|login required|logged out|"(?:loggedIn|authenticated)"\s*:\s*false/i.test(status))return false;
  return /\b(?:signed in|logged in|authenticated)\b(?!")|"(?:loggedIn|authenticated)"\s*:\s*true/i.test(status);
}
export async function checkClient(id,cwd,settings=process.env) {
  if(isApi(id))return apiStatus(id,settings);
  const installed=Boolean(localClientCommand(id,settings));
  try{
    if(!installed)return {installed,authenticated:false,identity:'',limits:[]};
    const status=await invoke(id,clients[id].status,cwd,12000,undefined,settings);
    const ok=confirmedClient(status)||(id==='trae'&&/已登录|登录成功/.test(status)&&!/未登录/.test(status));
    const email=ok && status.match(/[\w.+-]+@[\w.-]+\.[a-z]+/i)?.[0];
    const loginKey=email?createHash('sha256').update(id+'|'+email.toLowerCase()).digest('hex'):'';
    return {installed,authenticated:ok,loginKey,identity:ok?(email||clients[id].name):'',limits:[]};
  } catch {return {installed,authenticated:false,identity:'',limits:[]};}
}
export async function clientTurn(id,cwd,text,previous) {
  if(id==='trae'){
    const temp=mkdtempSync(join(tmpdir(),'swarm-trae-'));
    try{
      const file=join(temp,'answer.txt'),args=clientArgs(id,text);
      args.splice(-1,0,'-o',file);
      await invoke(id,args,cwd,720000,text);
      return {text:readFileSync(file,'utf8').trim(),model:'TRAE CLI',thread:''};
    }finally{rmSync(temp,{force:true,recursive:true});}
  }
  const out=await invoke(id,clientArgs(id,text,previous),cwd,720000);
  let reply;
  try{ reply=JSON.parse(out); }catch{throw Error('无法识别 '+clients[id].name+' 返回的 JSON');}
  check(!reply.is_error && reply.status!=='ERROR' && !reply.error,clients[id].name+' 未完成任务');
  const answer=reply.result || reply.response;
  check(typeof answer==='string' && answer.trim(), '客户端未返回可见内容');
  return {text:answer,thread:reply.session_id || reply.conversation_id || previous || '', model:reply.model || clients[id].name};
}
