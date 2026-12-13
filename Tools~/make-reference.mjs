// SPDX-License-Identifier: Apache-2.0
// Uses only the pinned Apache upstream, not the GPL game harness.
import fs from 'node:fs';
import { buildClothFromIndexedMesh } from '../ThirdParty~/TinyNeDO/mesh.js';
import { STEP_STAGES, encodeSubsteps } from '../ThirdParty~/TinyNeDO/step_sequence.js';
const cases = [];
for (const [name, nx, ny, curved] of [['square', 2, 2, false], ['curved', 7, 5, true], ['hierarchy', 17, 17, true]]) {
  const positions = [], indices = [], pins = [];
  for (let y = 0; y < ny; y++) for (let x = 0; x < nx; x++) {
    positions.push(x / (nx - 1), 1.5 - y / (ny - 1), curved ? 0.1 * Math.sin(x * 0.7) * Math.cos(y * 0.5) : 0);
    pins.push(y === 0 ? 1 : 0);
  }
  for (let y = 0; y < ny - 1; y++) for (let x = 0; x < nx - 1; x++) {
    const a = y * nx + x; indices.push(a, a + 1, a + nx, a + 1, a + nx + 1, a + nx);
  }
  const xyz = Float32Array.from(positions), triangles = Uint32Array.from(indices), pinMask = Float32Array.from(pins);
  const mesh = buildClothFromIndexedMesh(xyz, triangles, { pinMask });
  cases.push({ name, positions: Array.from(xyz), indices, pins, expected: mesh });
}
const out = new URL('../Tests/Reference/mesh.json', import.meta.url);
fs.mkdirSync(new URL('../Tests/Reference/', import.meta.url), { recursive: true });
fs.writeFileSync(out, JSON.stringify(cases, (_, v) => ArrayBuffer.isView(v) ? Array.from(v) : v));
console.log(`Created ${cases.length} mesh references from exact TinyNeDO source`);
const plans = [];
for (const enableEE of [false, true]) {
  const plan = { verts: 289, faces: 512, hinges: 736, edges: 800, tets: 0, clusters: 26, supers: 3,
    substeps: 2, iterations: 8, buckets: 1024, broadphaseEvery: 4, enableEE, indirect: 'pairs', rebuildArgs: 'rebuild' };
  const commands = []; let stage;
  encodeSubsteps({ setPipeline: p => { stage = p; }, setBindGroup() {},
    dispatchWorkgroups: workgroups => commands.push({ stage, workgroups, indirect: '', offset: 0 }),
    dispatchWorkgroupsIndirect: (indirect, offset) => commands.push({ stage, workgroups: 0, indirect, offset }),
  }, Object.fromEntries(STEP_STAGES.map(s => [s, [s, []]])), plan);
  plans.push({ plan, commands });
}
fs.writeFileSync(new URL('../Tests/Reference/dispatch.json', import.meta.url), JSON.stringify(plans));
console.log(`Created ${plans.length} full dispatch references, including v3 and VT/EE contact`);
