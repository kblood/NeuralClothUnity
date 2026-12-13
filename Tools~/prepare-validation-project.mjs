// SPDX-License-Identifier: Apache-2.0
// Create an independent project OUTSIDE the package root; never alter an existing project.
import fs from 'node:fs';import path from 'node:path';import {fileURLToPath} from 'node:url';
import {execFileSync} from 'node:child_process';
const root=fs.realpathSync.native(fileURLToPath(new URL('../',import.meta.url)));
const arg=process.argv.find(a=>a.startsWith('--project='))?.slice(10);
if(!arg)throw new Error('Supply --project=<new external directory>');
const destination=path.resolve(arg),parent=fs.realpathSync.native(path.dirname(destination));
const native=path.join(parent,path.basename(destination));
const relative=path.relative(root,native);
if(relative===''||(!relative.startsWith('..'+path.sep)&&relative!=='..'&&!path.isAbsolute(relative)))throw new Error('Validation project must be outside the package root');
if(fs.existsSync(native))throw new Error('Refusing to overwrite an existing project');
const revision=process.argv.find(a=>a.startsWith('--revision='))?.slice(11)??execFileSync('git',['rev-parse','HEAD'],{cwd:root,windowsHide:true}).toString().trim();
if(!/^[a-f0-9]{40}$/.test(revision))throw new Error('Use an exact published commit SHA');
fs.mkdirSync(native);
for(const directory of ['Assets/Editor','Packages','ProjectSettings'])fs.mkdirSync(path.join(native,directory),{recursive:true});
const copy=(source,dest)=>fs.copyFileSync(path.join(root,source),path.join(native,dest));
copy('TestProject~/Assets/Editor/Ci.cs','Assets/Editor/Ci.cs');
for(const name of ['ValidationPlayer','ValidationCapture','ContactProbe','ConformancePlayer','ParityPlayer'])copy(`TestProject~/Assets/${name}.cs`,`Assets/${name}.cs`);
fs.cpSync(path.join(root,'Samples~/ClothAndCapsules'),path.join(native,'Assets/ImportedSample'),{recursive:true});
fs.cpSync(path.join(root,'TestProject~/Assets/Resources'),path.join(native,'Assets/Resources'),{recursive:true});
copy('TestProject~/ProjectSettings/ProjectVersion.txt','ProjectSettings/ProjectVersion.txt');
const dependencies={'com.kblood.neuralcloth':`https://github.com/kblood/NeuralClothUnity.git#${revision}`,'com.unity.test-framework':'1.6.0'};
for(const name of ['animation','audio','imageconversion','jsonserialize','particlesystem','physics','screencapture','uielements','unitywebrequest'])dependencies['com.unity.modules.'+name]='1.0.0';
fs.writeFileSync(path.join(native,'Packages/manifest.json'),JSON.stringify({dependencies,testables:['com.kblood.neuralcloth']},null,2)+'\n');
console.log(`Created independent git-install project for ${revision}`);
