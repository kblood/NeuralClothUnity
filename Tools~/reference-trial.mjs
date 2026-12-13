// SPDX-License-Identifier: Apache-2.0
// Prepare loopback server outside GPU lock. The broker alone starts the GPU child.
import fs from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import {spawn} from 'node:child_process';
import {fileURLToPath} from 'node:url';
const root=fileURLToPath(new URL('../',import.meta.url));
const broker=process.argv.find(a=>a.startsWith('--broker='))?.slice(9)??process.cwd();
const server=http.createServer((req,res)=>{
  let name;try{name=decodeURIComponent(new URL(req.url,'http://127.0.0.1').pathname);}catch{res.writeHead(400).end();return;}
  const file=path.resolve(root,'.'+name);if(!file.startsWith(root)||file.includes(`${path.sep}.git${path.sep}`)){res.writeHead(403).end();return;}
  try{const data=fs.readFileSync(file);res.setHeader('Content-Type',file.endsWith('.js')?'text/javascript':file.endsWith('.html')?'text/html':'application/octet-stream');res.end(data);}catch{res.writeHead(404).end();}
});
await new Promise(r=>server.listen(0,'127.0.0.1',r));
try{
  const child=spawn(process.execPath,[path.join(broker,'scripts/gpu-run.mjs'),'--local','--exclusive','--','node',
    fileURLToPath(new URL('./browser-reference-run.mjs',import.meta.url)),`--server=http://127.0.0.1:${server.address().port}`],{cwd:broker,windowsHide:true,stdio:'inherit'});
  console.log(`Reference broker client pid=${child.pid}`);process.exitCode=await new Promise(r=>child.once('exit',c=>r(c??1)));
}finally{await new Promise(r=>server.close(r));}
