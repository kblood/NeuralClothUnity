// SPDX-License-Identifier: Apache-2.0
import fs from 'node:fs';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import test from 'node:test';
const root=new URL('../',import.meta.url);
const hash=bytes=>createHash('sha256').update(bytes).digest('hex');
test('pinned Apache source and weight bytes are unchanged',()=>{
  const manifest=JSON.parse(fs.readFileSync(new URL('ThirdParty~/upstream.json',root)));
  for(const [name,entry]of Object.entries(manifest))for(const [file,expected]of Object.entries(entry.files??{}))
    assert.equal(hash(fs.readFileSync(new URL(`ThirdParty~/${name}/${file}`,root))),expected,`${name}/${file}`);
  assert.deepEqual(fs.readFileSync(new URL('Runtime/Resources/NeuralCloth/Weights.bytes',root)),
    fs.readFileSync(new URL('ThirdParty~/TinyNeDO/weights/tiny_nedo_v3_w32.f32.bin',root)));
});
test('generated HLSL matches its compiler manifest',()=>{
  const path='Runtime/Resources/NeuralCloth/Shaders/';
  const manifest=JSON.parse(fs.readFileSync(new URL(path+'manifest.json',root)));
  for(const [name,module]of Object.entries(manifest.modules)){
    const bytes=fs.readFileSync(new URL(path+name+'.compute',root));assert.equal(hash(bytes),module.outputSha256,name);
    assert.doesNotMatch(bytes.toString(),/:\s*register\(/,'Unity must allocate all registers/root-signature slots');
    assert.ok(Object.keys(module.bindings).length>0);
  }
});
test('sample scene references its own stable script and excludes test-only code',()=>{
  const sample='Samples~/ClothAndCapsules/';
  const guid=/guid: (\w+)/.exec(fs.readFileSync(new URL(sample+'ClothDemo.cs.meta',root),'utf8'))[1];
  const scene=fs.readFileSync(new URL(sample+'ClothAndCapsules.unity',root),'utf8');
  assert.doesNotMatch(scene,/ValidationPlayer|ConformancePlayer|ParityPlayer/);
  const scripts=[...scene.matchAll(/m_Script: \{fileID: \d+, guid: (\w+)/g)].map(m=>m[1]);
  assert.deepEqual(scripts,[guid]);
});
