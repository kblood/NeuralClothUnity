// SPDX-License-Identifier: Apache-2.0
import fs from 'node:fs';
const source = new URL('../Samples~/ClothAndCapsules/ClothDemo.cs',import.meta.url);
const dest = new URL('../TestProject~/Assets/Demo/ClothDemo.cs',import.meta.url);
fs.mkdirSync(new URL('../TestProject~/Assets/Demo/',import.meta.url),{recursive:true});
fs.copyFileSync(source,dest);
const fixture=JSON.parse(fs.readFileSync(new URL('../Tests/Reference/mesh.json',import.meta.url))).find(x=>x.name==='curved');
fs.mkdirSync(new URL('../TestProject~/Assets/Resources/',import.meta.url),{recursive:true});
fs.writeFileSync(new URL('../TestProject~/Assets/Resources/parity-input.json',import.meta.url),JSON.stringify({positions:fixture.positions,indices:fixture.indices,pins:fixture.pins}));
console.log('Prepared independent project with original CC0 procedural sample');
