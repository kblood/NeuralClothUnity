// SPDX-License-Identifier: Apache-2.0
import fs from 'node:fs';import{spawn}from'node:child_process';import{fileURLToPath}from'node:url';
const root=new URL('../',import.meta.url);
const results=new URL('TestResults~/conformance/results/unity-f32/',root);fs.mkdirSync(results,{recursive:true});
for(const id of ['cloth_hang','cloth_pin_drag','cloth_capsule'])fs.copyFileSync(new URL('TestResults~/unity-conformance/'+id+'.tnpk',root),new URL(id+'.tnpk',results));
const child=spawn(process.execPath,[fileURLToPath(new URL('ThirdParty~/TinyNeDO/conformance/compare.mjs',root)),
  '--packs',fileURLToPath(new URL('TestResults~/conformance/packs/',root)),'--results',fileURLToPath(new URL('TestResults~/conformance/results/',root)),
  '--require','unity-f32','--report',fileURLToPath(new URL('TestResults~/conformance/report.json',root))],{windowsHide:true,stdio:'inherit'});
process.exitCode=await new Promise(r=>child.once('exit',c=>r(c??1)));
