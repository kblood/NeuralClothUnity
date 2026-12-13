// SPDX-License-Identifier: Apache-2.0
// Packs come directly from the pinned upstream, not from any game project.
import fs from 'node:fs';
import {createHash} from 'node:crypto';
import {SCENES} from '../ThirdParty~/TinyNeDO/conformance/scenes.mjs';
import {packScene} from '../ThirdParty~/TinyNeDO/conformance/pack_scenes.mjs';
import {decodeTnpk,fnv1a64Words} from '../ThirdParty~/TinyNeDO/conformance/lib/tnpk.mjs';
const root=new URL('../',import.meta.url),third=new URL('ThirdParty~/TinyNeDO/',root);
const manifestFile=new URL('ThirdParty~/upstream.json',root),manifest=JSON.parse(fs.readFileSync(manifestFile));
function audit(dir,relative='conformance/'){
  for(const entry of fs.readdirSync(dir,{withFileTypes:true})){
    if(entry.name==='out')continue;const name=relative+entry.name,url=new URL(name,third);
    if(entry.isDirectory())audit(url,name+'/');else manifest.TinyNeDO.files[name]=createHash('sha256').update(fs.readFileSync(url)).digest('hex');
  }
}
audit(new URL('conformance/',third));fs.writeFileSync(manifestFile,JSON.stringify(manifest,null,2)+'\n');
const ids=['cloth_hang','cloth_pin_drag','cloth_capsule'];
for(const directory of ['TestProject~/Assets/Resources/Conformance/','TestResults~/conformance/packs/'])fs.mkdirSync(new URL(directory,root),{recursive:true});
for(const id of ids){
  const {bytes}=packScene(SCENES.find(s=>s.id===id));
  for(const family of ['f32','f16']){
    const golden=decodeTnpk(fs.readFileSync(new URL(`conformance/goldens/${family}/${id}.tnpk`,third)));
    if([...golden.get('meta.pack_fnv1a64')].join()!==[...fnv1a64Words(bytes)].join())throw new Error('Golden pack mismatch '+id);
  }
  fs.writeFileSync(new URL('TestProject~/Assets/Resources/Conformance/'+id+'.bytes',root),bytes);
  fs.writeFileSync(new URL('TestResults~/conformance/packs/'+id+'.tnpk',root),bytes);
}
console.log('Prepared3 upstream golden-compatible input packs for Unity');
