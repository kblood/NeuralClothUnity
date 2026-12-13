// SPDX-License-Identifier: Apache-2.0
// Reproducible translation of the pinned upstream WGSL; no hand-reimplemented physics kernels.
import fs from 'node:fs';
import { createHash } from 'node:crypto';
import { translate, nagaVersion } from 'naga-wasm';
import { createBroadphasePipelines } from '../ThirdParty~/TinyNeDO/broadphase.js';

const root = new URL('../', import.meta.url), source = new URL('ThirdParty~/TinyNeDO/', root);
const output = new URL('Runtime/Resources/NeuralCloth/Shaders/', root);
fs.mkdirSync(output, { recursive: true });
let support;
// Capture the upstream's pure shader source. No GPU or browser is opened by this build tool.
createBroadphasePipelines({ createShaderModule: o => { support = o.code; return {}; }, createComputePipeline: () => ({}) }, {});
const modules = {
  Physics: fs.readFileSync(new URL('shaders/physics_grad.wgsl', source), 'utf8'),
  Dat: fs.readFileSync(new URL('shaders/planar_dat.wgsl', source), 'utf8'),
  Neural: fs.readFileSync(new URL('shaders/tiny_nedo_v2.wgsl', source), 'utf8'),
  Super: fs.readFileSync(new URL('shaders/tiny_nedo_v3_super.wgsl', source), 'utf8'),
  Tetrahedra: fs.readFileSync(new URL('shaders/tet_grad.wgsl', source), 'utf8'),
  Broadphase: support,
};
const manifest = { compiler: 'naga-wasm 31.1.0', nagaVersion, precision: 'FP32 network; v3 weights', modules: {} };
let failed = false;
for (const [name, wgsl] of Object.entries(modules)) {
  try {
    const result = translate({ from: 'wgsl', to: 'hlsl', source: wgsl, writeOptions: { shaderModel: '6_0' } });
    const entries = result.reflection.entryPoints;
    for (const [entry, value] of Object.entries(entries)) if (!value.name) throw new Error(`${entry}: ${JSON.stringify(value)}`);
    const header = '// SPDX-License-Identifier: Apache-2.0\n// Generated from pinned TinyNeDO; see NOTICE and Tools~/compile-shaders.mjs.\n#pragma only_renderers d3d11\n#pragma use_dxc\n'
      + Object.values(entries).map(v => `#pragma kernel ${v.name}`).join('\n') + '\n';
    const bindings = {};
    for (const match of result.code.matchAll(/(?:cbuffer|(?:RW)?ByteAddressBuffer) (\w+) : register\(([but])(\d+)(?:, space(\d+))?\)/g))
      bindings[`${match[4] ?? 0}:${match[3]}`] = { name:match[1],constant:match[2]==='b' };
    // Unity generates its own root signature. WGSL group register spaces are not
    // Unity binding slots: retaining them makes DX12 PSO creation fail at runtime.
    // Preserve the name/group map above, then let Unity allocate every register.
    const text = header + result.code.replace(/\s*:\s*register\([^)]*\)/g,'');
    fs.writeFileSync(new URL(`${name}.compute`, output), text);
    manifest.modules[name] = { sourceSha256: createHash('sha256').update(wgsl).digest('hex'),
      outputSha256: createHash('sha256').update(text).digest('hex'), entries, bindings };
    console.log(name, Object.keys(entries).length, 'entry points translated');
  } catch (e) { failed = true; console.error(name, e.formatted ?? e.stack); }
}
fs.writeFileSync(new URL('manifest.json', output), JSON.stringify(manifest, null, 2));
if (failed) process.exitCode = 1;
