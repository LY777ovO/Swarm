import {randomBytes, X509Certificate} from 'node:crypto';
import {connect as tlsConnect} from 'node:tls';
import {request as httpsRequest} from 'node:https';
import {isIP} from 'node:net';
import {networkInterfaces} from 'node:os';
import {existsSync, mkdirSync, readFileSync} from 'node:fs';
import {join} from 'node:path';
import {check, run, same, save} from './util.mjs';

export function privateIpv4(host) {
  if(isIP(host)!==4)return false;
  const [a,b]=host.split('.').map(Number);
  return a===10||a===127||a===192&&b===168||a===172&&b>=16&&b<=31||a===100&&b>=64&&b<=127;
}

export function lanAddresses() {
  return [...new Set(Object.values(networkInterfaces()).flat()
    .filter(entry=>entry&&!entry.internal&&privateIpv4(entry.address)).map(entry=>entry.address))];
}

function pairingEndpoint(value) {
  const url=new URL(value);
  check(url.protocol==='https:'&&privateIpv4(url.hostname)&&!url.username&&!url.password&&
    url.pathname==='/'&&!url.search&&!url.hash,'连接码中的地址不是有效的私网 HTTPS 主机');
  return url;
}

export function makePairingCode(url, certificate, invitation) {
  const endpoint=pairingEndpoint(url);
  const fingerprint=new X509Certificate(certificate).fingerprint256.replaceAll(':','').toLowerCase();
  const packed=Buffer.from(JSON.stringify([endpoint.origin,fingerprint,invitation])).toString('base64url');
  return 'SW1-'+packed;
}

export function readPairingCode(code) {
  const value=String(code).trim();
  check(/^SW1-[a-zA-Z0-9_-]{80,400}$/.test(value),'连接码格式不正确，请重新复制完整连接码');
  let fields;
  try{fields=JSON.parse(Buffer.from(value.slice(4),'base64url').toString('utf8'));}catch{}
  check(Array.isArray(fields)&&fields.length===3,'连接码无效');
  const [url,fingerprint,invitation]=fields;
  check(typeof url==='string'&&typeof fingerprint==='string'&&typeof invitation==='string'&&
    /^[a-f0-9]{64}$/.test(fingerprint)&&/^[a-f0-9]{48}$/.test(invitation),'连接码无效');
  return {url:pairingEndpoint(url),fingerprint,invitation};
}

function connectionError(error) {
  if(error.code==='ECONNREFUSED')
    return new Error('主机没有接受连接。请确认主机正在运行 MergeBees，并重新生成连接码。');
  if(['ETIMEDOUT','EHOSTUNREACH','ENETUNREACH','ECONNRESET'].includes(error.code))
    return new Error('连不到主机。请确认两台电脑在同一局域网或私网，且主机防火墙允许 MergeBees 连接。');
  return error;
}

function pinnedCertificate(url,fingerprint) {
  // Bootstrap trust from the certificate pin in the out-of-band invitation.
  // This socket carries no HTTP request or credential.
  return new Promise((resolve,reject)=>{
    const socket=tlsConnect({host:url.hostname,port:Number(url.port||443),rejectUnauthorized:false,minVersion:'TLSv1.2'});
    socket.setTimeout(6500,()=>socket.destroy(new Error('连接主机超时，请确认电脑在同一局域网')));
    socket.once('error',error=>reject(connectionError(error)));
    socket.once('secureConnect',()=>{
      try{
        const raw=socket.getPeerCertificate().raw;
        check(raw,'主机未提供证书');
        const cert=new X509Certificate(raw);
        const actual=cert.fingerprint256.replaceAll(':','').toLowerCase();
        check(same(actual,fingerprint),'主机证书和连接码不一致，请重新向主机获取连接码');
        resolve(cert.toString());
      }catch(error){reject(error);}
      finally{socket.destroy();}
    });
  });
}

export async function redeemPairingCode(code,name,driver='codex',loginKey='') {
  const {url,fingerprint,invitation}=readPairingCode(code);
  const cert=await pinnedCertificate(url,fingerprint);
  const data=JSON.stringify({invitation,name,driver,loginKey});
  const reply=await new Promise((resolve,reject)=>{
    const req=httpsRequest(new URL('/pair/redeem',url),{
      ca:cert,method:'POST',minVersion:'TLSv1.2',
      headers:{'Content-Type':'application/json','Content-Length':Buffer.byteLength(data)},
    },res=>{
      let raw='';
      res.setEncoding('utf8');
      res.on('data',chunk=>{raw+=chunk;if(raw.length>4096)req.destroy(new Error('Invalid pairing response'));});
      res.on('error',error=>reject(connectionError(error)));
      res.on('end',()=>{
        try{
          const result=JSON.parse(raw);
          check(res.statusCode===200,result.error||'配对未完成');
          resolve(result);
        }catch(error){reject(error);}
      });
    });
    req.setTimeout(6500,()=>req.destroy(new Error('等待主机确认配对超时')));
    req.on('error',error=>reject(connectionError(error)));
    req.end(data);
  });
  check(/^pc-[a-z0-9-]{6,36}$/.test(reply.id)&&/^[a-f0-9]{48}$/.test(reply.key),'主机返回的配对凭据无效');
  return {id:reply.id,key:reply.key,cert,url:url.origin};
}

export async function managedLanTls(directory,host) {
  check(privateIpv4(host),'请选择本机私网 IPv4 地址');
  const path=join(directory,'lan-'+host+'.json');
  if(existsSync(path)){
    const stored=JSON.parse(readFileSync(path,'utf8'));
    const certificate=new X509Certificate(stored.cert);
    if(Date.parse(certificate.validTo)>Date.now())return {cert:stored.cert,options:{pfx:Buffer.from(stored.pfx,'base64'),passphrase:stored.passphrase}};
  }
  check(process.platform==='win32','自动创建局域网证书目前支持 Windows');
  const passphrase=randomBytes(24).toString('hex');
  const script=`
$ErrorActionPreference='Stop'
$config=[Console]::In.ReadToEnd() | ConvertFrom-Json
$rsa=[System.Security.Cryptography.RSA]::Create(2048)
$padding=[System.Security.Cryptography.RSASignaturePadding]::Pkcs1
$hash=[System.Security.Cryptography.HashAlgorithmName]::SHA256
$request=[System.Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=Swarm LAN',$rsa,$hash,$padding)
$san=[System.Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
$san.AddIpAddress([Net.IPAddress]::Parse($config.host))
$request.CertificateExtensions.Add($san.Build())
$cert=$request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-5),[DateTimeOffset]::UtcNow.AddDays(365))
try {
  [pscustomobject]@{
    der=[Convert]::ToBase64String($cert.RawData)
    pfx=[Convert]::ToBase64String($cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx,$config.passphrase))
  } | ConvertTo-Json -Compress
} finally { $cert.Dispose(); $rsa.Dispose() }
`;
  const shell=join(process.env.SystemRoot||'C:\\Windows','System32','WindowsPowerShell','v1.0','powershell.exe');
  const answer=await new Promise((resolve,reject)=>{
    const encoded=Buffer.from(script,'utf16le').toString('base64');
    const child=run(shell,['-NoProfile','-NonInteractive','-EncodedCommand',encoded],{stdio:['pipe','pipe','ignore']});
    let raw='';
    const timeout=setTimeout(()=>child.kill(),12000);
    child.stdin.on('error',()=>{});
    child.stdin.end(JSON.stringify({host,passphrase}));
    child.stdout.setEncoding('utf8');
    child.stdout.on('data',chunk=>{raw+=chunk;if(raw.length>30000)child.kill();});
    child.once('error',error=>{clearTimeout(timeout);reject(error);});
    child.once('close',code=>{
      clearTimeout(timeout);
      try{check(code===0,'Windows 未能创建局域网证书');resolve(JSON.parse(raw));}
      catch(error){reject(error);}
    });
  });
  const cert=new X509Certificate(Buffer.from(answer.der,'base64')).toString();
  mkdirSync(directory,{recursive:true});
  save(path,{cert,pfx:answer.pfx,passphrase});
  return {cert,options:{pfx:Buffer.from(answer.pfx,'base64'),passphrase}};
}
