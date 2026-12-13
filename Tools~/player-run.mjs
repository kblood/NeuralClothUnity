// SPDX-License-Identifier: Apache-2.0
import fs from 'node:fs';
import {spawn} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
import os from 'node:os';
if(process.env.OPENCITY_LOCK_HELD!=='1')throw new Error('Use gpu-run.mjs --local');
const root=fileURLToPath(new URL('../',import.meta.url));
const executable=process.argv.find(a=>a.startsWith('--player='))?.slice(9);
if(!executable)throw new Error('Supply --player=<independent validation executable>');
if(!fs.existsSync(executable))throw new Error('Build the independent validation player first');
const modes=process.argv.find(a=>a.startsWith('--modes='))?.slice(8).split(',')??['conformance','component','nocompute','off'];
if(!modes.length||modes.some(m=>!['conformance','component','nocompute','off'].includes(m)))throw new Error('Invalid player modes');
for(const mode of modes){
  const resultRoot=path.join(root,'TestResults~');fs.mkdirSync(resultRoot,{recursive:true});
  const out=path.join(resultRoot,'unity-'+mode);
  if(fs.existsSync(out)){
    const native=fs.realpathSync.native(out),parent=fs.realpathSync.native(resultRoot);
    if(path.dirname(native)!==parent||path.basename(native)!=='unity-'+mode)throw new Error('Refusing linked or escaping player output');
    fs.rmSync(native,{recursive:true,force:true});
  }
  fs.mkdirSync(out,{recursive:true});
  const cpu=()=>os.cpus().reduce((s,c)=>({idle:s.idle+c.times.idle,total:s.total+Object.values(c.times).reduce((a,b)=>a+b,0)}),{idle:0,total:0});
  const before=cpu(),started=Date.now();
  const child=spawn(executable,['-batchmode',...(mode==='nocompute'?['-nographics']:['-force-d3d12']),'-logFile',path.join(out,'player.log'),'--output',out,
    ...(mode==='conformance'||mode==='off'?['--'+mode]:[])],
    {cwd:path.dirname(executable),windowsHide:true,stdio:'ignore'});
  console.log(`own Unity ${mode} player pid=${child.pid}`);
  let timedOut=false;const timer=setTimeout(()=>{timedOut=true;child.kill('SIGKILL');},180000);
  let code;try{code=await new Promise(r=>child.once('exit',r));}finally{clearTimeout(timer);}
  const after=cpu();fs.writeFileSync(path.join(out,'load.json'),JSON.stringify({label:'shared PC',elapsedMs:Date.now()-started,cpuBusyPercent:100*(1-(after.idle-before.idle)/(after.total-before.total))},null,2));
  if(code!==0||timedOut)throw new Error(`Unity ${mode} result exit${code}, timeout=${timedOut}; inspect own player.log`);
  const log=fs.readFileSync(path.join(out,'player.log'),'utf8');
  if(/could not create a compute pipeline|Exception:|\bShader error\b/.test(log))throw new Error(`Unity ${mode} native/error log failed validation`);
  if(mode==='conformance'){
    const comparator=spawn(process.execPath,[path.join(root,'Tools~/compare-conformance.mjs')],{cwd:root,windowsHide:true,stdio:'inherit'});
    if(await new Promise(r=>comparator.once('exit',r))!==0)throw new Error('Unity upstream golden gate failed; stopping before later players');
  }
  console.log(`Unity ${mode} completed`);
}
