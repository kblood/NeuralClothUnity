// SPDX-License-Identifier: Apache-2.0
// Only the pinned Apache upstream and original test input; no game code/assets.
import {buildClothFromIndexedMesh} from '../ThirdParty~/TinyNeDO/mesh.js';
import {TinyNedoWebGPUSolver} from '../ThirdParty~/TinyNeDO/engine.js';
window.runReference=async()=>{
  const fixture=(await fetch('../Tests/Reference/mesh.json').then(r=>r.json())).find(x=>x.name==='curved');
  const mesh=buildClothFromIndexedMesh(Float32Array.from(fixture.positions),Uint32Array.from(fixture.indices),{pinMask:Float32Array.from(fixture.pins)});
  const adapter=await navigator.gpu.requestAdapter({powerPreference:'high-performance'});
  if(!adapter||adapter.info?.isFallbackAdapter)throw new Error('Hardware WebGPU is required');
  const device=await adapter.requestDevice();const errors=[];device.addEventListener('uncapturederror',e=>errors.push(e.error.message));
  const solver=await TinyNedoWebGPUSolver.load(device,mesh,'../ThirdParty~/TinyNeDO',{preferF16:false,preferSubgroups:false});
  const n=mesh.pinned.length,read=device.createBuffer({size:n*16,usage:GPUBufferUsage.COPY_DST|GPUBufferUsage.MAP_READ});
  const targets=new Float32Array(n*4),samples=[];
  try{
    for(let frame=1;frame<=120;frame++){
      const shift=Math.fround(.025*Math.sin(frame*.05));
      for(let i=0;i<n;i++){targets.set(fixture.positions.slice(i*3,i*3+3),i*4);targets[4*i]+=shift;targets[4*i+3]=fixture.pins[i];}
      solver.setPinTargets(targets);
      const enc=device.createCommandEncoder();solver.encodeStep(enc,{dt:1/60,substeps:2,iterations:8,capsules:[{a:[.5,.65,0],b:[.5,1.05,0],radius:.17,vel:[0,0,0]}]});
      if([1,30,120].includes(frame))enc.copyBufferToBuffer(solver.posCurrBuf,0,read,0,n*16);
      device.queue.submit([enc.finish()]);
      if([1,30,120].includes(frame)){
        await read.mapAsync(GPUMapMode.READ);samples.push({frame,positions:Array.from(new Float32Array(read.getMappedRange()))});read.unmap();
      }
    }
    await device.queue.onSubmittedWorkDone();if(errors.length)throw new Error(errors.join('\n'));
    return{fixture:'curved',sourceCommit:'f75915d6b3a58e9aceff3924bcd55795c2e20c84',precision:'FP32',settings:{substeps:2,iterations:8,dt:1/60},samples,
      comparisonTolerance:{absoluteMetres:.002,relative:1e-4},note:'GPU floating-point atomics/reduction ordering differs across backends; verify all samples against this predeclared tolerance.'};
  }finally{read.destroy();device.destroy();}
};window.ready=true;
