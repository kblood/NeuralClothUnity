// SPDX-License-Identifier: Apache-2.0
// Original basic edge-projection fallback, not NeDO inference; intentionally has no self-contact.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeuralCloth.Unity
{
    internal sealed class CpuFallback
    {
        public readonly Vector3[] Positions;
        private readonly Vector3[] velocity, before;
        private readonly float[] rest, inverse;
        private readonly uint[] edges;
        public CpuFallback(ClothMesh mesh, float[] xyz)
        {
            int n = mesh.VertexCount; Positions = new Vector3[n]; velocity = new Vector3[n]; before = new Vector3[n]; inverse = new float[n];
            for (int i = 0; i < n; i++) { Positions[i] = new Vector3(xyz[3 * i], xyz[3 * i + 1], xyz[3 * i + 2]); inverse[i] = mesh.Pinned[i] > 0.5f ? 0 : 1 / Math.Max(mesh.Positions[4 * i + 3], 1e-8f); }
            edges = mesh.Edges; rest = new float[edges.Length / 2];
            for (int i = 0; i < rest.Length; i++) rest[i] = Vector3.Distance(Positions[edges[2 * i]], Positions[edges[2 * i + 1]]);
        }
        public void Step(float dt, float[] targets, IReadOnlyList<CapsuleInput> caps, SimulationSettings settings)
        {
            float h = dt / 2, drag = Mathf.Exp(-settings.Damping * h);
            for (int sub = 0; sub < 2; sub++)
            {
                for (int i = 0; i < Positions.Length; i++)
                {
                    before[i] = Positions[i];
                    if (inverse[i] == 0) { Positions[i] = new Vector3(targets[3 * i], targets[3 * i + 1], targets[3 * i + 2]); continue; }
                    velocity[i] = (velocity[i] + Vector3.down * settings.Gravity * h) * drag;
                    Positions[i] += velocity[i] * h;
                }
                for (int iteration = 0; iteration < 3; iteration++)
                {
                    for (int k = 0; k < rest.Length; k++)
                    {
                        uint a = edges[2 * k], b = edges[2 * k + 1]; Vector3 d = Positions[b] - Positions[a]; float l = d.magnitude, sum = inverse[a] + inverse[b];
                        if (l < 1e-8f || sum == 0) continue;
                        Vector3 correction = d * ((l - rest[k]) / (l * (sum + 1e-7f / (h * h))));
                        Positions[a] += inverse[a] * correction; Positions[b] -= inverse[b] * correction;
                    }
                    for (int i = 0; i < Positions.Length; i++)
                    {
                        if (inverse[i] == 0) continue;
                        Vector3 p = Positions[i]; p.y = Math.Max(p.y, settings.FloorY);
                        for (int ci = 0; ci < caps.Count; ci++)
                        {
                            var cap = caps[ci];
                            Vector3 ab = cap.B - cap.A;
                            float t = Mathf.Clamp01(Vector3.Dot(p - cap.A, ab) / Math.Max(ab.sqrMagnitude, 1e-12f));
                            Vector3 q = cap.A + ab * t, away = p - q; float distance = away.magnitude;
                            if (distance < cap.Radius) p = q + (distance > 1e-8f ? away / distance : Vector3.right) * cap.Radius;
                        }
                        Positions[i] = p;
                    }
                }
                for (int i = 0; i < Positions.Length; i++) velocity[i] = (Positions[i] - before[i]) / h;
            }
        }
    }
}
