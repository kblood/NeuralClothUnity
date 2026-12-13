// SPDX-License-Identifier: Apache-2.0
import fs from 'node:fs';
const source = new URL('../Samples~/ClothAndCapsules/ClothDemo.cs',import.meta.url);
const dest = new URL('../TestProject~/Assets/Demo/ClothDemo.cs',import.meta.url);
fs.mkdirSync(new URL('../TestProject~/Assets/Demo/',import.meta.url),{recursive:true});
fs.copyFileSync(source,dest);
console.log('Prepared independent project with original CC0 procedural sample');
