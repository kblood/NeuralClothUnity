// SPDX-License-Identifier: Apache-2.0
// Export our independent test scene, removing the test controller and using the sample script GUID.
import fs from 'node:fs';import{randomUUID}from'node:crypto';import{pathToFileURL}from'node:url';
const root=new URL('../',import.meta.url),sample=new URL('Samples~/ClothAndCapsules/',root);
const projectArg=process.argv.find(a=>a.startsWith('--project='))?.slice(10);
const project=projectArg?pathToFileURL(projectArg.replaceAll('\\','/').replace(/\/$/,'')+'/'):new URL('TestProject~/',root);
const guid=()=>randomUUID().replaceAll('-','');
const scriptMeta=new URL('ClothDemo.cs.meta',sample);
if(!fs.existsSync(scriptMeta))fs.writeFileSync(scriptMeta,`fileFormatVersion: 2\nguid: ${guid()}\n`);
const sampleGuid=/guid: (\w+)/.exec(fs.readFileSync(scriptMeta,'utf8'))[1];
const sourceGuid=/guid: (\w+)/.exec(fs.readFileSync(new URL('Assets/Demo/ClothDemo.cs.meta',project),'utf8'))[1];
let scene=fs.readFileSync(new URL('Assets/Generated/Demo.unity',project),'utf8');
const blocks=scene.split(/(?=^--- !u!)/m),removed=blocks.filter(b=>/Assembly-CSharp::Validation(?:Player|Capture)|UniversalAdditionalCameraData/.test(b));
if(removed.length!==3)throw new Error('Expected two test controllers and optional URP camera component');
scene=blocks.filter(b=>!removed.includes(b)).join('');
for(const block of removed){const id=/&([0-9]+)/.exec(block)[1];scene=scene.replace(new RegExp(`^  - component: \\{fileID: ${id}\\}\\r?\\n`,'m'),'');}
scene=scene.replaceAll(sourceGuid,sampleGuid).replace('m_EditorClassIdentifier: Assembly-CSharp::NeuralCloth.Samples.ClothDemo','m_EditorClassIdentifier: ');
fs.writeFileSync(new URL('ClothAndCapsules.unity',sample),scene);
const sceneMeta=new URL('ClothAndCapsules.unity.meta',sample);
if(!fs.existsSync(sceneMeta))fs.writeFileSync(sceneMeta,`fileFormatVersion: 2\nguid: ${guid()}\n`);
console.log('Exported original CC0 sample scene with one sample script, no test controller');
