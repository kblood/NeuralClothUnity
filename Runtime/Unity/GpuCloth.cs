// SPDX-License-Identifier: Apache-2.0
// Unity buffer/dispatch adaptation of pinned TinyNeDO engine.js and broadphase.js; see NOTICE.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace NeuralCloth.Unity
{
    public readonly struct CapsuleInput
    {
        public readonly Vector3 A, B, Velocity;
        public readonly float Radius;
        public CapsuleInput(Vector3 a, Vector3 b, float radius, Vector3 velocity) { A = a; B = b; Radius = radius; Velocity = velocity; }
    }

    public sealed class SimulationSettings
    {
        public float Gravity = 9.81f, Damping = 0.3f, Mu = 30, Ka = 30;
        public float ContactRadius = 0.012f, ContactStiffness = 18000, Friction = 0.35f;
        public float QueryRadius = 0.036f, FloorY, WindDrag;
        public Vector3 Wind;
        public float WindLift = 0.35f, WarpScale = 1, WeftScale = 1, SdfStiffness = 50000;
        public Vector4 Sphere = new Vector4(0, -10, 0, 0);
        public Vector3 SphereVelocity;
        public bool EnableEdgeEdge = true, UsePinTargets = true;
    }

    public sealed class GpuCloth : IDisposable
    {
        private readonly ClothMesh mesh;
        private readonly Dictionary<string, GraphicsBuffer> buffers = new Dictionary<string, GraphicsBuffer>();
        private readonly Dictionary<string, ComputeShader> shaders = new Dictionary<string, ComputeShader>();
        private readonly Dictionary<string, (ComputeShader Shader, int Kernel, PassSpec Spec)> passes = new Dictionary<string, (ComputeShader, int, PassSpec)>();
        private readonly Dictionary<(ClothQuality, bool), IReadOnlyList<DispatchCommand>> plans = new Dictionary<(ClothQuality, bool), IReadOnlyList<DispatchCommand>>();
        private readonly uint[] sim = new uint[64], dat = new uint[32], capsules = new uint[388];
        private readonly float[] pins;
        private readonly int n, f, h, e, c, supers, buckets, vtCapacity, eeCapacity;
        private int capsuleCount;
        private ComputeShader normalShader;
        private int normalKernel;
        public long BufferBytes { get; private set; }
        public GraphicsBuffer PositionBuffer => buffers["posCurrBuf"];
        public GraphicsBuffer NormalBuffer => buffers["renderNormals"];
        public static bool Supported => SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12;

        public GpuCloth(ClothMesh mesh, byte[] weights = null)
        {
            if (!Supported) throw new NotSupportedException("Initial target requires Direct3D12 compute; use fallback on other devices.");
            this.mesh = mesh ?? throw new ArgumentNullException(nameof(mesh));
            n = mesh.VertexCount; f = mesh.Faces.Length / 4; h = mesh.Hinges.Length / 4; e = mesh.Edges.Length / 2;
            c = mesh.Coarse.InverseSize.Length; supers = mesh.Super.InverseSize.Length;
            if (n > 16384) throw new ArgumentException("This version caps one cloth at 16384 vertices.");
            buckets = 1024; while (buckets < Math.Max(f, e)) buckets *= 2;
            vtCapacity = Math.Max(65536, 16 * n); eeCapacity = Math.Max(65536, 16 * e);
            pins = new float[n * 4];
            try
            {
                weights ??= Resources.Load<TextAsset>("NeuralCloth/Weights")?.bytes;
                if (weights == null || weights.Length != 13384 * 4) throw new ArgumentException("The FP32 TinyNeDO v3 weight asset is required.");
                Allocate(weights);
                foreach (PassSpec spec in GeneratedBindings.Passes)
                {
                    if (!shaders.TryGetValue(spec.Module, out ComputeShader shader))
                    {
                        var asset = Resources.Load<ComputeShader>("NeuralCloth/Shaders/" + spec.Module);
                        if (!asset) throw new InvalidOperationException("Missing compute shader: " + spec.Module);
                        shader = Object.Instantiate(asset); shaders.Add(spec.Module, shader);
                    }
                    int kernel = shader.FindKernel(spec.Entry);
                    if (kernel < 0) throw new InvalidOperationException("Unsupported compute kernel: " + spec.Entry);
                    foreach (BindingSpec binding in spec.Bindings)
                        if (!buffers.ContainsKey(binding.BufferName)) throw new InvalidOperationException("Missing buffer: " + binding.BufferName);
                    passes.Add(spec.Stage, (shader, kernel, spec));
                }
                foreach (ClothQuality q in new[] { ClothQuality.Medium, ClothQuality.High })
                {
                    var preset = QualityPreset.For(q);
                    foreach (bool ee in new[] { false, true })
                        plans[(q, ee)] = DispatchPlan.Build(n, f, h, e, c, supers, buckets, preset.Substeps, preset.Iterations, ee);
                }
                var row = new uint[n + 1]; var adjacency = new List<uint>[n];
                for (int i = 0; i < n; i++) adjacency[i] = new List<uint>();
                for (uint fi = 0; fi < f; fi++) for (int k = 0; k < 3; k++) adjacency[mesh.Faces[fi * 4 + k]].Add(fi);
                var faceIds = new List<uint>();
                for (int i = 0; i < n; i++) { row[i] = (uint)faceIds.Count; faceIds.AddRange(adjacency[i]); }
                row[n] = (uint)faceIds.Count; Data("renderRow", row); Data("renderFaces", faceIds.ToArray()); New("renderNormals", n * 16);
                normalShader = Object.Instantiate(Resources.Load<ComputeShader>("NeuralCloth/Shaders/Normals"));
                normalKernel = normalShader.FindKernel("BuildNormals");
                normalShader.SetInt("_VertexCount", n);
                normalShader.SetBuffer(normalKernel, "_Positions", PositionBuffer); normalShader.SetBuffer(normalKernel, "_Faces", buffers["facesBuf"]);
                normalShader.SetBuffer(normalKernel, "_FaceRow", buffers["renderRow"]); normalShader.SetBuffer(normalKernel, "_FaceIds", buffers["renderFaces"]);
                normalShader.SetBuffer(normalKernel, "_Normals", NormalBuffer); BuildNormals();
            }
            catch { Dispose(); throw; }
        }

        private GraphicsBuffer New(string name, int bytes, bool constant = false, bool indirect = false)
        {
            bytes = Math.Max(16, ((bytes + 15) / 16) * 16);
            var target = constant ? GraphicsBuffer.Target.Constant : GraphicsBuffer.Target.Raw;
            if (indirect) target |= GraphicsBuffer.Target.IndirectArguments;
            var buffer = new GraphicsBuffer(target, bytes / 4, 4); buffer.name = "NeuralCloth " + name;
            buffer.SetData(new uint[bytes / 4]); // Undefined GPU allocation contents must never enter the optimizer.
            buffers.Add(name, buffer); BufferBytes += bytes; return buffer;
        }
        private void Data(string name, Array data, bool constant = false)
        {
            int bytes = Buffer.ByteLength(data); var buffer = New(name, bytes, constant);
            var words = new uint[(bytes + 3) / 4]; Buffer.BlockCopy(data, 0, words, 0, bytes); if (words.Length > 0) buffer.SetData(words);
        }
        private void Allocate(byte[] weights)
        {
            New("simUniformBuf", 256, true); New("datUniformBuf", 128, true); New("capSetBuf", 1552, true);
            Data("nedoUniformBuf", new uint[] { (uint)n, (uint)((n + 63) / 64), (uint)c, 0 }, true);
            Data("tetUniformBuf", new uint[4], true); New("pinTargetsBuf", n * 16);
            Data("weightsBuf", weights); Data("facesBuf", mesh.Faces); Data("dmBuf", mesh.FaceDmInverse); Data("areaBuf", mesh.FaceArea);
            Data("hingesBuf", mesh.Hinges); Data("hingeWBuf", mesh.HingeWeight); Data("edgesBuf", mesh.Edges); Data("restPosBuf", mesh.RestPositions);
            Data("tetsBuf", new uint[4]); Data("tetDmBuf", new float[12]); Data("tetMatBuf", new float[4]);
            Data("csrRowBuf", mesh.Row); Data("csrNbrBuf", mesh.Neighbors); Data("clusterIdBuf", mesh.Coarse.ClusterId);
            Data("clusterInvBuf", mesh.Coarse.InverseSize); Data("coarseRowBuf", mesh.Coarse.Row); Data("coarseNbrBuf", mesh.Coarse.Neighbors);
            Data("posCurrBuf", mesh.Positions); Data("inertialBuf", mesh.Positions); Data("candidateBuf", mesh.Positions);
            var vel = new float[n * 4]; for (int i = 0; i < n; i++) vel[4 * i + 3] = mesh.Pinned[i]; Data("velCurrBuf", vel);
            foreach (string key in new[] { "gradBuf", "rawGradBuf", "lastGradBuf", "lastUpdateBuf", "updateOutBuf", "predDispBuf", "dirBuf" }) New(key, n * 16);
            New("gradAccBuf", n * 32); New("fracU32Buf", n * 4);
            float scale = (float)Math.Log(1e-4); Data("logScaleBuf", new float[] { scale, scale, scale, 0, scale, scale, scale, 0 });
            New("reduceStatsBuf", ((n + 63) / 64) * 16); New("h0Buf", n * 128); New("vBuf", n * 128); New("poolAccBuf", 128);
            foreach (string key in new[] { "coarseAccBuf", "coarseHBuf", "coarseOutBuf" }) New(key, c * 128);
            Data("superUniformBuf", new uint[] { (uint)c, (uint)supers, 0, 0 }, true);
            Data("superIdBuf", mesh.Super.ClusterId); Data("superInvBuf", mesh.Super.InverseSize);
            Data("superRowBuf", mesh.Super.Row); Data("superNbrBuf", mesh.Super.Neighbors);
            foreach (string key in new[] { "superAccBuf", "superHBuf", "superOutBuf" }) New(key, Math.Max(supers, 1) * 128);
            PairBuffers("vt", mesh.Faces, 4, 3, f, n); PairBuffers("ee", mesh.Edges, 2, 2, e, e);
            New("bp_vtPairs", vtCapacity * 8); New("bp_eePairs", eeCapacity * 8); New("bp_pairCounts", 16);
            New("bp_indirect", 32, indirect: true); New("bp_rebuildArgs", 96, indirect: true);
            New("bp_blockSums", ((Math.Max(buckets, Math.Max(n, e)) + 1023) / 1024) * 4);
            Data("bp_scan_table", new uint[] { (uint)buckets, (uint)buckets, 0, 0 }, true);
            Data("bp_scan_vtQ", new uint[] { (uint)n, 0, (uint)n, 0 }, true);
            Data("bp_scan_eeQ", new uint[] { (uint)e, 0, (uint)e, 0 }, true);
            Data("bp_checkUniform", new uint[] { (uint)vtCapacity, (uint)eeCapacity, (uint)n, (uint)e, (uint)(2 * buckets), 1, 0, 0 }, true);
        }
        private void PairBuffers(string kind, uint[] indices, int stride, int corners, int elements, int queries)
        {
            float half = 0;
            for (int i = 0; i < elements; i++) for (int axis = 0; axis < 3; axis++)
            {
                float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                for (int j = 0; j < corners; j++) { float x = mesh.RestPositions[4 * indices[i * stride + j] + axis]; lo = Math.Min(lo, x); hi = Math.Max(hi, x); }
                half = Math.Max(half, 0.5f * (hi - lo));
            }
            var table = new float[2 * buckets + 16]; table[2 * buckets + 2] = half > 0 ? 4 * half : float.PositiveInfinity;
            Data("bp_" + kind + "_table", table);
            New("bp_" + kind + "_cells", Math.Max(elements, 1) * 32); New("bp_" + kind + "_elems", Math.Max(elements, 1) * 32);
            New("bp_" + kind + "_rank", Math.Max(elements, 1) * 8); New("bp_" + kind + "_q", Math.Max(queries, 1) * 8);
        }
        private static uint Bits(float f) => unchecked((uint)BitConverter.SingleToInt32Bits(f));
        private static void V(uint[] a, int offset, Vector3 v, float w = 0) { a[offset] = Bits(v.x); a[offset + 1] = Bits(v.y); a[offset + 2] = Bits(v.z); a[offset + 3] = Bits(w); }
        public void SetPins(float[] xyz)
        {
            if (xyz.Length != n * 3) throw new ArgumentException("Pins require one xyz target per vertex.");
            for (int i = 0; i < n; i++) { pins[4 * i] = xyz[3 * i]; pins[4 * i + 1] = xyz[3 * i + 1]; pins[4 * i + 2] = xyz[3 * i + 2]; pins[4 * i + 3] = mesh.Pinned[i]; }
            buffers["pinTargetsBuf"].SetData(pins);
        }
        public void ResetPositions(float[] xyz)
        {
            if (xyz.Length != n * 3) throw new ArgumentException();
            var positions = (float[])mesh.Positions.Clone(); var velocity = new float[n * 4];
            for (int i = 0; i < n; i++) { for (int k = 0; k < 3; k++) positions[4 * i + k] = xyz[3 * i + k]; velocity[4 * i + 3] = mesh.Pinned[i]; }
            foreach (string key in new[] { "posCurrBuf", "inertialBuf", "candidateBuf" }) buffers[key].SetData(positions);
            buffers["velCurrBuf"].SetData(velocity);
            foreach (string key in new[] { "lastGradBuf", "lastUpdateBuf" }) buffers[key].SetData(new uint[n * 4]);
            float scale = (float)Math.Log(1e-4); buffers["logScaleBuf"].SetData(new float[] { scale, scale, scale, 0, scale, scale, scale, 0 });
            SetPins(xyz); BuildNormals();
        }
        public void SetCapsules(IReadOnlyList<CapsuleInput> inputs)
        {
            if (inputs.Count > 32) throw new ArgumentException("At most32 capsules are supported.");
            Array.Clear(capsules, 0, capsules.Length); capsuleCount = inputs.Count; capsules[0] = (uint)capsuleCount;
            for (int i = 0; i < inputs.Count; i++) { var p = inputs[i]; int o = 4 + 12 * i; V(capsules, o, p.A, p.Radius); V(capsules, o + 4, p.B); V(capsules, o + 8, p.Velocity); }
            buffers["capSetBuf"].SetData(capsules);
        }
        public void Step(float frameDt, ClothQuality quality, SimulationSettings p)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            if (float.IsNaN(frameDt) || float.IsInfinity(frameDt) || frameDt <= 0 || frameDt > 0.1f || !plans.TryGetValue((quality, p.EnableEdgeEdge), out var plan)) throw new ArgumentOutOfRangeException();
            UploadParameters(frameDt, quality, p);
            foreach (DispatchCommand cmd in plan)
            {
                var pass = passes[cmd.Stage];
                foreach (BindingSpec b in pass.Spec.Bindings)
                {
                    GraphicsBuffer buffer = buffers[b.BufferName];
                    if (b.Constant) pass.Shader.SetConstantBuffer(b.ShaderName, buffer, 0, buffer.count * buffer.stride);
                    else pass.Shader.SetBuffer(pass.Kernel, b.ShaderName, buffer);
                }
                if (cmd.Indirect.Length == 0) pass.Shader.Dispatch(pass.Kernel, cmd.Workgroups, 1, 1);
                else pass.Shader.DispatchIndirect(pass.Kernel, buffers[cmd.Indirect == "pairs" ? "bp_indirect" : "bp_rebuildArgs"], (uint)cmd.Offset);
            }
        }
        // Kept separate so the independent golden test can check the gradient without advancing a trajectory.
        private void UploadParameters(float frameDt, ClothQuality quality, SimulationSettings p)
        {
            float dt = frameDt / QualityPreset.For(quality).Substeps, bulk = p.Mu + p.Ka;
            Array.Clear(sim, 0, sim.Length); Array.Clear(dat, 0, dat.Length);
            sim[0] = (uint)n; sim[1] = (uint)f; sim[2] = (uint)h; sim[3] = (uint)e;
            sim[4] = Bits(dt); sim[5] = Bits(p.Gravity); sim[6] = Bits(p.Damping); sim[7] = Bits(p.Mu); sim[8] = Bits(bulk);
            sim[9] = Bits((bulk * (1e-10f - 1) - p.Mu) / 2e-10f); sim[10] = Bits(p.ContactRadius); sim[11] = Bits(p.ContactStiffness);
            sim[12] = Bits(p.Friction); sim[13] = Bits(0.01f); sim[14] = Bits(p.QueryRadius);
            sim[21] = (uint)vtCapacity; sim[22] = Bits(mesh.RestExclusionRadiusSquared); sim[23] = (uint)(buckets - 1);
            V(sim, 24, p.Sphere, p.Sphere.w); V(sim, 28, p.SphereVelocity, p.SdfStiffness);
            V(sim, 32, new Vector3(0, -10, 0)); V(sim, 36, new Vector3(0.1f, 0.1f, 0.1f), 0.085f);
            V(sim, 40, Vector3.right); V(sim, 44, Vector3.up); V(sim, 48, Vector3.forward);
            sim[52] = (uint)eeCapacity; sim[53] = p.EnableEdgeEdge ? 1u : 0u; sim[54] = (uint)capsuleCount; sim[55] = p.UsePinTargets ? 1u : 0u;
            V(sim, 56, p.Wind, p.WindDrag); sim[60] = Bits(p.WarpScale); sim[61] = Bits(p.WeftScale); sim[62] = Bits(p.WindLift); sim[63] = Bits(p.FloorY);
            dat[0] = (uint)n; dat[1] = (uint)f; dat[2] = Bits(dt); dat[3] = Bits(0.85f); dat[4] = Bits(p.QueryRadius * 0.45f);
            dat[5] = Bits(p.Sphere.w); dat[6] = Bits(p.FloorY); dat[7] = (uint)capsuleCount; V(dat, 8, p.Sphere); V(dat, 12, new Vector3(0, -10, 0));
            V(dat, 16, new Vector3(0.1f, 0.1f, 0.1f)); V(dat, 20, Vector3.right); V(dat, 24, Vector3.up); V(dat, 28, Vector3.forward);
            buffers["simUniformBuf"].SetData(sim); buffers["datUniformBuf"].SetData(dat);
        }
        public void ReadPositions(float[] xyzw) { if (xyzw.Length != n * 4) throw new ArgumentException(); PositionBuffer.GetData(xyzw); }
        public void BuildNormals() => normalShader.Dispatch(normalKernel, (n + 63) / 64, 1, 1);
        public void Dispose() { foreach (var b in buffers.Values) b.Dispose(); buffers.Clear(); foreach (var s in shaders.Values) if (s) Object.Destroy(s); if (normalShader) Object.Destroy(normalShader); shaders.Clear(); passes.Clear(); }
    }
}
