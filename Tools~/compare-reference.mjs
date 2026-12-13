// SPDX-License-Identifier: Apache-2.0
import fs from 'node:fs';
const [browserFile,unityFile]=process.argv.slice(2);
if(!browserFile||!unityFile)throw new Error('Usage: compare-reference.mjs <browser-fp32.json> <unity-fp32.json>');
const browser=JSON.parse(fs.readFileSync(browserFile)),unity=JSON.parse(fs.readFileSync(unityFile));
const tolerance=browser.comparisonTolerance;
let failures=0,maxAbsoluteMetres=0;
const rows=[];
for(const expected of browser.samples){
  const actual=unity.samples.find(x=>x.frame===expected.frame);if(!actual||actual.positions.length!==expected.positions.length)throw new Error('Missing or mismatched snapshot');
  let max=0,rms=0,count=0;
  for(let i=0;i<actual.positions.length;i++){
    if(i%4===3)continue; // mass is checked independently in the exact mesh reference tests
    const a=actual.positions[i],b=expected.positions[i],d=Math.abs(a-b);
    if(!Number.isFinite(a)||d>tolerance.absoluteMetres+tolerance.relative*Math.abs(b))failures++;
    max=Math.max(max,d);rms+=d*d;count++;
  }
  maxAbsoluteMetres=Math.max(maxAbsoluteMetres,max);rows.push({frame:expected.frame,maxAbsoluteMetres:max,rmsMetres:Math.sqrt(rms/count)});
}
const result={pass:failures===0,failures,tolerance,maxAbsoluteMetres,snapshots:rows};
fs.writeFileSync(new URL('../test-results/parity.json',import.meta.url),JSON.stringify(result,null,2));
console.log(JSON.stringify(result,null,2));if(failures)process.exitCode=1;
