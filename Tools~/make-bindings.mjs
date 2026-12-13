// SPDX-License-Identifier: Apache-2.0
// Capture the Apache upstream's bind groups using an in-memory fake device (NO GPU).
import fs from 'node:fs';
import { createHash } from 'node:crypto';
import { buildClothFromIndexedMesh } from '../ThirdParty~/TinyNeDO/mesh.js';
const source = new URL('../ThirdParty~/TinyNeDO/', import.meta.url);
const hash = text => createHash('sha256').update(text).digest('hex');
globalThis.GPUBufferUsage = { MAP_READ: 1, COPY_SRC: 4, COPY_DST: 8, VERTEX: 32, UNIFORM: 64, STORAGE: 128, INDIRECT: 256 };
let code = fs.readFileSync(new URL('engine.js', source), 'utf8');
code = code.replace(/from "\.\/(.*?)"/g, (_, file) => `from ${JSON.stringify(new URL(file, source).href)}`);
code = code.replace(/((?:this\.)?(\w+)\s*=\s*)mkBuf\(/g, '$1namedBuf("$2", ');
code = code.replace('    const restPos =', '    const namedBuf = (label, ...args) => { const b = mkBuf(...args); b.label = label; return b; };\n    const restPos =');
const { TinyNedoWebGPUSolver } = await import('data:text/javascript;base64,' + Buffer.from(code).toString('base64'));
const shaders = Object.fromEntries([['physics', 'physics_grad'], ['tet', 'tet_grad'], ['nedo', 'tiny_nedo_v2'], ['dat', 'planar_dat'], ['superV3', 'tiny_nedo_v3_super']]
  .map(([name, file]) => [name, fs.readFileSync(new URL(`shaders/${file}.wgsl`, source), 'utf8')]));
const modules = new Map(Object.entries(shaders).map(([name, text]) => [hash(text), { physics: 'Physics', tet: 'Tetrahedra', nedo: 'Neural', dat: 'Dat', superV3: 'Super' }[name]]));
class BufferStub { constructor(desc) { Object.assign(this, desc); this.bytes = new Uint8Array(desc.size); } }
const device = {
  limits: { maxStorageBufferBindingSize: 1 << 27, maxBufferSize: 1 << 28 },
  createBuffer: desc => new BufferStub(desc),
  queue: { writeBuffer: (b, offset, data) => b.bytes.set(new Uint8Array(data.buffer ?? data, data.byteOffset ?? 0, data.byteLength), offset) },
  createShaderModule: ({ code }) => ({ module: modules.get(hash(code)) ?? 'Broadphase' }),
  createComputePipeline: ({ compute }) => ({ module: compute.module.module, entry: compute.entryPoint, getBindGroupLayout(group) { return { ...this, group }; } }),
  createBindGroup: desc => desc,
};
const mesh = buildClothFromIndexedMesh(new Float32Array([0, 0, 0, 1, 0, 0, 0, 1, 0]), new Uint32Array([0, 1, 2]));
const weights = fs.readFileSync(new URL('weights/tiny_nedo_v3_w32.f32.bin', source));
const core = new TinyNedoWebGPUSolver(device, mesh, weights, shaders);
core.broadphase.ensureEE(); core.bindPairPasses();
const bp = core.broadphase;
for (const kind of ['vt', 'ee']) for (const [key, buffer] of Object.entries(bp[kind])) buffer.label = `bp_${kind}_${key}`;
for (const key of ['vtPairs', 'eePairs', 'placeholder', 'pairCounts', 'indirect', 'rebuildArgs', 'blockSums', 'checkUniform']) bp[key].label = `bp_${key}`;
for (const [key, buffer] of Object.entries(bp.scanUniforms)) buffer.label = `bp_scan_${key}`;
const manifest = JSON.parse(fs.readFileSync(new URL('../Runtime/Resources/NeuralCloth/Shaders/manifest.json', import.meta.url)));
const registers = new Map();
for (const module of Object.keys(manifest.modules)) {
  const hlsl = fs.readFileSync(new URL(`../Runtime/Resources/NeuralCloth/Shaders/${module}.compute`, import.meta.url), 'utf8');
  const map = new Map();
  for (const line of hlsl.split('\n')) {
    const m = /(?:cbuffer|(?:RW)?ByteAddressBuffer) (\w+) : register\(([but])(\d+)(?:, space(\d+))?\)/.exec(line);
    if (m) map.set(`${m[4] ?? 0}:${m[3]}`, { name: m[1], constant: m[2] === 'b' });
  }
  registers.set(module, map);
}
const passes = [];
for (const [stage, [pipeline, groups]] of Object.entries(core.stepStages())) {
  const module = pipeline.module, entry = manifest.modules[module].entries[pipeline.entry].name;
  const bindings = groups.flatMap((bg, group) => bg ? bg.entries.map(e => {
    const symbol = registers.get(module).get(`${group}:${e.binding}`);
    if (!symbol || !e.resource.buffer.label) throw new Error(`Unknown binding ${stage} group${group}:${e.binding}`);
    return { ...symbol, buffer: e.resource.buffer.label };
  }) : []);
  passes.push({ stage, module, entry, bindings });
}
const quote = s => JSON.stringify(s);
const cs = '// SPDX-License-Identifier: Apache-2.0\n// Generated from pinned TinyNeDO and Naga reflection. Do not edit; run Tools~/make-bindings.mjs.\nnamespace NeuralCloth { public static class GeneratedBindings { public static readonly PassSpec[] Passes = new PassSpec[] {\n'
  + passes.map(p => `new PassSpec(${quote(p.stage)}, ${quote(p.module)}, ${quote(p.entry)}, new BindingSpec[] {${p.bindings.map(b => `new BindingSpec(${quote(b.name)}, ${quote(b.buffer)}, ${b.constant})`).join(', ')}}),`).join('\n')
  + '\n}; } }\n';
fs.writeFileSync(new URL('../Runtime/Core/GeneratedBindings.cs', import.meta.url), cs);
fs.writeFileSync(new URL('../Tests/Reference/bindings.json', import.meta.url), JSON.stringify(passes));
console.log(`Captured ${passes.length} passes and ${passes.reduce((n, p) => n + p.bindings.length, 0)} buffer bindings from upstream`);
