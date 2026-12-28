// Coalesce identical frames in the indexed GIF stream produced by MotionPreview.
import {readFileSync,writeFileSync,mkdirSync} from 'node:fs';
import {resolve,join} from 'node:path';
import assert from 'node:assert/strict';
const dir=resolve('docs/media');
mkdirSync(dir,{recursive:true});
for(const [source,target] of [['showcase-dark','accounts'],['dispatch','dispatch'],['showcase-en-dark','accounts-en'],['dispatch-en','dispatch-en'],
 ['pairing','pairing'],['pairing-en','pairing-en']]){
 const data=readFileSync(join('.swarm','launch-'+source+'.gif'));
 assert.equal(data.toString('ascii',0,6),'GIF89a');
 let i=13+(data[10]&128?6<<(data[10]&7):0);
 assert.equal(data[i+1],255);
 i+=19;
 const chunks=[data.subarray(0,i)];
 let last=null,count=0,delay=0;
 while(data[i]===33 && data[i+1]===249){
   const start=i;
   i+=8;
   assert.equal(data[i],44);
   const flags=data[i+9];i+=11+(flags&128?6<<(flags&7):0);
   while(data[i])i+=data[i]+1;
   i++;
   count++;
   const block=data.subarray(start,i);
   const t=block.readUInt16LE(4);
   delay+=t;
   if(last && block.subarray(8).equals(last.subarray(8))){
     last.writeUInt16LE(last.readUInt16LE(4)+t,4);
   }else{
     last=Buffer.from(block);
     chunks.push(last);
   }
 }
 assert.equal(data[i],59);
 assert.equal(i+1,data.length);
 assert.ok(count>=120 && delay>=900);
 const out=Buffer.concat([...chunks,Buffer.from([59])]);
 writeFileSync(join(dir,target+'.gif'),out);
 console.log(target,{frames:count,encodedFrames:chunks.length-1,durationMs:delay*10,bytes:out.length});
}
