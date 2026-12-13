// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeuralCloth.Unity
{
    [DisallowMultipleComponent]
    public sealed class NeuralClothComponent : MonoBehaviour
    {
        public ClothQuality quality = ClothQuality.Low;
        public CapsuleCollider[] colliders = Array.Empty<CapsuleCollider>();
        [Tooltip("Red vertex color above0.5 pins the vertex. If no colors exist, pin the top edge.")]
        public bool pinTopWhenUnpainted = true;
        public Color color = new Color(0.12f, 0.35f, 0.65f);
        public Vector3 wind;
        [Min(0)] public float windDrag;
        public float floorY;
        public ClothBackend Backend { get; private set; }
        public string FallbackReason { get; private set; }
        public long BufferBytes => gpu?.BufferBytes ?? 0;
        private Renderer source;
        private SkinnedMeshRenderer skinned;
        private Mesh input, scratch, proxyMesh;
        private GameObject proxy;
        private Material material;
        private GpuCloth gpu;
        private CpuFallback cpu;
        private ClothMesh model;
        private ClothQuality lastQuality;
        private readonly FixedStepClock clock = new FixedStepClock();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<CapsuleInput> capsules = new List<CapsuleInput>();
        private Vector3[] previousCenters;
        private float[] targets;
        private readonly SimulationSettings settings = new SimulationSettings();
        private bool sourceWasEnabled;
        private bool sourceUpdatedOffscreen;
        private Vector3 previousRoot;

        private void OnEnable()
        {
            try { Initialize(); } catch (Exception e) { FallbackReason = e.Message; Debug.LogWarning("Neural Cloth disabled: " + e.Message, this); Release(); }
        }
        private void Initialize()
        {
            source = GetComponent<Renderer>(); skinned = source as SkinnedMeshRenderer;
            sourceWasEnabled = source && source.enabled;
            if (skinned) sourceUpdatedOffscreen = skinned.updateWhenOffscreen;
            input = skinned ? skinned.sharedMesh : GetComponent<MeshFilter>()?.sharedMesh;
            if (!source || !input || !input.isReadable) throw new InvalidOperationException("A readable MeshFilter/MeshRenderer or SkinnedMeshRenderer is required.");
            scratch = new Mesh();
            if (skinned) skinned.updateWhenOffscreen = true;
            colliders ??= Array.Empty<CapsuleCollider>();
            targets = new float[input.vertexCount * 3]; FillTargets();
            var pins = new float[input.vertexCount]; var colors = input.colors;
            var restVertices = input.vertices; var rest = new float[targets.Length];
            float top = float.NegativeInfinity; foreach (var v in restVertices) top = Math.Max(top, v.y);
            for (int i = 0; i < pins.Length; i++)
            {
                pins[i] = colors.Length == pins.Length ? (colors[i].r > 0.5f ? 1 : 0) : pinTopWhenUnpainted && restVertices[i].y >= top - 0.001f ? 1 : 0;
                Vector3 p = transform.TransformPoint(restVertices[i]); rest[3 * i] = p.x; rest[3 * i + 1] = p.y; rest[3 * i + 2] = p.z;
            }
            var tri = input.triangles; var indices = new uint[tri.Length]; for (int i = 0; i < tri.Length; i++) indices[i] = (uint)tri[i];
            model = ClothMeshBuilder.Build(rest, indices, pins);
            proxy = new GameObject("Neural Cloth proxy"); proxyMesh = Instantiate(input); proxy.AddComponent<MeshFilter>().sharedMesh = proxyMesh;
            var renderer = proxy.AddComponent<MeshRenderer>(); renderer.sharedMaterials = source.sharedMaterials;
            previousCenters = new Vector3[Math.Min(colliders.Length, 32)];
            previousRoot = transform.position;
            SelectBackend();
        }
        private void SelectBackend()
        {
            gpu?.Dispose(); gpu = null; cpu = null; if (material) Destroy(material); material = null;
            Backend = QualityPreset.Select(quality, GpuCloth.Supported, true, model.VertexCount <= 2048);
            FallbackReason = null;
            if (Backend == ClothBackend.TinyNedoV3)
            {
                try
                {
                    gpu = new GpuCloth(model); gpu.ResetPositions(targets);
                    var shader = Resources.Load<Shader>("NeuralCloth/Cloth");
                    if (!shader || !shader.isSupported) throw new NotSupportedException("URP cloth rendering shader unsupported.");
                    material = new Material(shader); material.SetColor("_BaseColor", color);
                    material.SetBuffer("_Positions", gpu.PositionBuffer); material.SetBuffer("_Normals", gpu.NormalBuffer);
                    proxy.GetComponent<MeshRenderer>().sharedMaterial = material;
                }
                catch (Exception e)
                {
                    gpu?.Dispose(); gpu = null; FallbackReason = e.Message;
                    Backend = model.VertexCount <= 2048 ? ClothBackend.CpuFallback : ClothBackend.Skinned;
                    Debug.LogWarning("Neural Cloth fallback: " + e.Message, this);
                }
            }
            if (Backend == ClothBackend.CpuFallback)
            {
                cpu = new CpuFallback(model, targets); proxy.GetComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
                FallbackReason ??= quality == ClothQuality.Low ? "Low tier uses basic CPU edge cloth." : "Compute unavailable; basic CPU edge cloth.";
            }
            if (Backend == ClothBackend.Skinned) FallbackReason = quality == ClothQuality.Off ? "Cloth disabled." : "Unsupported compute and CPU cloth budget exceeded.";
            source.enabled = Backend == ClothBackend.Skinned && sourceWasEnabled;
            proxy.SetActive(Backend != ClothBackend.Skinned); lastQuality = quality; clock.Reset();
        }
        private void FillTargets()
        {
            if (skinned) { skinned.BakeMesh(scratch); scratch.GetVertices(vertices); } else input.GetVertices(vertices);
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 p = transform.TransformPoint(vertices[i]); targets[3 * i] = p.x; targets[3 * i + 1] = p.y; targets[3 * i + 2] = p.z;
            }
        }
        public void Rebuild() { Release(); if (isActiveAndEnabled) Initialize(); }
        private void LateUpdate()
        {
            if (model == null || !source) return;
            if (Backend == ClothBackend.Skinned && quality == lastQuality) return;
            FillTargets(); if (quality != lastQuality) SelectBackend();
            if (Backend == ClothBackend.Skinned) return;
            if (Vector3.Distance(previousRoot, transform.position) > 0.5f) { SelectBackend(); Array.Clear(previousCenters, 0, previousCenters.Length); }
            previousRoot = transform.position;
            settings.Wind = wind; settings.WindDrag = windDrag; settings.FloorY = floorY;
            capsules.Clear();
            for (int i = 0; i < previousCenters.Length; i++)
            {
                CapsuleCollider cap = colliders[i]; if (!cap || !cap.enabled) continue;
                Vector3 scale = cap.transform.lossyScale, direction = cap.direction == 0 ? Vector3.right : cap.direction == 1 ? Vector3.up : Vector3.forward;
                float axisScale = Mathf.Abs(scale[cap.direction]);
                float radiusScale = cap.direction == 0 ? Math.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)) : cap.direction == 1 ? Math.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) : Math.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                float radius = cap.radius * radiusScale, half = Math.Max(0, cap.height * axisScale * 0.5f - radius);
                Vector3 center = cap.transform.TransformPoint(cap.center), axis = cap.transform.TransformDirection(direction).normalized;
                Vector3 velocity = previousCenters[i] == Vector3.zero ? Vector3.zero : (center - previousCenters[i]) / Math.Max(Time.deltaTime, 1e-6f);
                capsules.Add(new CapsuleInput(center - axis * half, center + axis * half, radius, velocity)); previousCenters[i] = center;
            }
            try
            {
                if (gpu != null) { gpu.SetPins(targets); gpu.SetCapsules(capsules); }
                int steps = clock.Advance(Time.deltaTime);
                for (int i = 0; i < steps; i++) { if (gpu != null) gpu.Step((float)clock.StepSeconds, quality, settings); else cpu.Step((float)clock.StepSeconds, targets, capsules, settings); }
                if (gpu != null) gpu.BuildNormals();
                else { proxyMesh.vertices = cpu.Positions; proxyMesh.RecalculateNormals(); }
                proxyMesh.bounds = new Bounds(transform.position, Vector3.one * 20);
            }
            catch (Exception e)
            {
                gpu?.Dispose(); gpu = null;
                Backend = model.VertexCount <= 2048 ? ClothBackend.CpuFallback : ClothBackend.Skinned;
                cpu = Backend == ClothBackend.CpuFallback ? new CpuFallback(model, targets) : null;
                proxy.GetComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
                proxy.SetActive(cpu != null); source.enabled = cpu == null && sourceWasEnabled;
                FallbackReason = "Simulation failed; fallback selected: " + e.Message; clock.Reset();
                Debug.LogWarning(FallbackReason, this);
            }
        }
        private void OnDisable() => Release();
        private void Release()
        {
            if (proxy) proxy.SetActive(false);
            gpu?.Dispose(); gpu = null; cpu = null; model = null;
            if (source) source.enabled = sourceWasEnabled;
            if (skinned) skinned.updateWhenOffscreen = sourceUpdatedOffscreen;
            if (proxy) Destroy(proxy); if (proxyMesh) Destroy(proxyMesh); if (scratch) Destroy(scratch); if (material) Destroy(material);
        }
    }
}
