// SPDX-License-Identifier: Apache-2.0
import fs from 'node:fs';
import {spawn} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
if(process.env.OPENCITY_LOCK_HELD!=='1')throw new Error('Use gpu-run.mjs --local');
const root=fileURLToPath(new URL('../',import.meta.url));
const executable=process.argv.find(a=>a.startsWith('--player='))?.slice(9)??path.join(root,'TestProject~/Builds/win64/NeuralCloth.exe');
if(!fs.existsSync(executable))throw new Error('Build the independent validation player first');
for(const mode of ['parity','component']){
  const out=path.join(root,'test-results','unity-'+mode);fs.mkdirSync(out,{recursive:true});
  const child=spawn(executable,['-force-d3d12','-logFile',path.join(out,'player.log'),'--output',out,...(mode==='parity'?['--parity']:[])],
    {cwd:path.dirname(executable),windowsHide:true,stdio:'ignore'});
  console.log(`own Unity ${mode} player pid=${child.pid}`);
  let timedOut=false;const timer=setTimeout(()=>{timedOut=true;child.kill('SIGKILL');},180000);
  let code;try{code=await new Promise(r=>child.once('exit',r));}finally{clearTimeout(timer);}
  if(code!==0||timedOut)throw new Error(`Unity ${mode} result exit${code}, timeout=${timedOut}; inspect own player.log`);
  console.log(`Unity ${mode} completed`);
}
