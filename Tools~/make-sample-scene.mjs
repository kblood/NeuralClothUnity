// SPDX-License-Identifier: Apache-2.0
// Export our independent test scene, removing the test controller and using the sample script GUID.
import fs from 'node:fs';import{randomUUID}from'node:crypto';
const root=new URL('../',import.meta.url),sample=new URL('Samples~/ClothAndCapsules/',root);
const guid=()=>randomUUID().replaceAll('-','');
const scriptMeta=new URL('ClothDemo.cs.meta',sample);
if(!fs.existsSync(scriptMeta))fs.writeFileSync(scriptMeta,`fileFormatVersion: 2\nguid: ${guid()}\n`);
const sampleGuid=/guid: (\w+)/.exec(fs.readFileSync(scriptMeta,'utf8'))[1];
const sourceGuid=/guid: (\w+)/.exec(fs.readFileSync(new URL('TestProject~/Assets/Demo/ClothDemo.cs.meta',root),'utf8'))[1];
let scene=fs.readFileSync(new URL('TestProject~/Assets/Generated/Demo.unity',root),'utf8');
const blocks=scene.split(/(?=^--- !u!)/m),controller=blocks.find(b=>b.includes('Assembly-CSharp::ValidationPlayer'));
if(!controller)throw new Error('Expected our own test controller');
const id=/&([0-9]+)/.exec(controller)[1];
scene=blocks.filter(b=>b!==controller).join('').replace(new RegExp(`^  - component: \\{fileID: ${id}\\}\\r?\\n`,'m'),'')
  .replaceAll(sourceGuid,sampleGuid).replace('m_EditorClassIdentifier: Assembly-CSharp::NeuralCloth.Samples.ClothDemo','m_EditorClassIdentifier: ');
fs.writeFileSync(new URL('ClothAndCapsules.unity',sample),scene);
const sceneMeta=new URL('ClothAndCapsules.unity.meta',sample);
if(!fs.existsSync(sceneMeta))fs.writeFileSync(sceneMeta,`fileFormatVersion: 2\nguid: ${guid()}\n`);
console.log('Exported original CC0 sample scene with one sample script, no test controller');
