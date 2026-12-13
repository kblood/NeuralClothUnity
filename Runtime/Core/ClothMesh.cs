// SPDX-License-Identifier: Apache-2.0
// Adapted from TinyNeDO mesh.js, f75915d6b3a58e9aceff3924bcd55795c2e20c84.
using System;
using System.Collections.Generic;

namespace NeuralCloth
{
    public sealed class CoarseGraph
    {
        public uint[] ClusterId = Array.Empty<uint>();
        public float[] InverseSize = Array.Empty<float>();
        public uint[] Row = Array.Empty<uint>();
        public uint[] Neighbors = Array.Empty<uint>();
    }

    /// <summary>Upstream-compatible packed arrays, in metres and world Y-up.</summary>
    public sealed class ClothMesh
    {
        public float[] Positions = Array.Empty<float>(); // xyz, mass
        public float[] RestPositions = Array.Empty<float>(); // xyz, layer
        public float[] Pinned = Array.Empty<float>();
        public uint[] Faces = Array.Empty<uint>(); // i,j,k,failed
        public float[] FaceDmInverse = Array.Empty<float>();
        public float[] FaceArea = Array.Empty<float>();
        public uint[] Hinges = Array.Empty<uint>(); // opposite0, opposite1, edge0, edge1
        public float[] HingeWeight = Array.Empty<float>();
        public uint[] Edges = Array.Empty<uint>();
        public uint[] Row = Array.Empty<uint>();
        public uint[] Neighbors = Array.Empty<uint>();
        public CoarseGraph Coarse = new CoarseGraph();
        public CoarseGraph Super = new CoarseGraph();
        public float AverageEdge;
        public float RestExclusionRadiusSquared;
        public int VertexCount => Positions.Length / 4;
    }

    public static class ClothMeshBuilder
    {
        private readonly struct V
        {
            public readonly double X, Y, Z;
            public V(double x, double y, double z) { X = x; Y = y; Z = z; }
            public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
            public static V operator -(V a, V b) => new V(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            public static V operator *(V a, double s) => new V(a.X * s, a.Y * s, a.Z * s);
            public static double Dot(V a, V b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }
        private sealed class Edge
        {
            public uint A, B;
            public readonly List<(uint Opposite, double Area)> Uses = new List<(uint, double)>();
        }
        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        private static V At(float[] xyz, uint i) => new V(xyz[i * 3], xyz[i * 3 + 1], xyz[i * 3 + 2]);

        public static ClothMesh Build(float[] xyz, uint[] triangles, float[] pins = null,
            float density = 0.28f, float bending = 1.2e-4f, int clusterSize = 16, int layer = 0)
        {
            if (xyz == null || xyz.Length < 9 || xyz.Length % 3 != 0) throw new ArgumentException("Positions must contain complete xyz vertices.");
            if (triangles == null || triangles.Length == 0 || triangles.Length % 3 != 0) throw new ArgumentException("Indices must contain complete triangles.");
            int n = xyz.Length / 3, f = triangles.Length / 3;
            if (pins != null && pins.Length != n) throw new ArgumentException("One pin value is required per vertex.");
            if (!Finite(density) || density <= 0 || !Finite(bending) || bending < 0 || clusterSize < 1) throw new ArgumentException("Invalid material or cluster size.");
            foreach (float v in xyz) if (!Finite(v)) throw new ArgumentException("Position is non-finite.");
            if (pins != null) foreach (float v in pins) if (!Finite(v)) throw new ArgumentException("Pin is non-finite.");
            foreach (uint i in triangles) if (i >= n) throw new ArgumentException("Triangle index is outside the vertex array.");
            var m = new ClothMesh { Positions = new float[n * 4], RestPositions = new float[n * 4],
                Pinned = new float[n], Faces = new uint[f * 4], FaceDmInverse = new float[f * 4], FaceArea = new float[f] };
            var adjacency = new SortedSet<uint>[n];
            var mass = new float[n];
            for (int i = 0; i < n; i++)
            {
                for (int c = 0; c < 3; c++) m.Positions[4 * i + c] = m.RestPositions[4 * i + c] = xyz[3 * i + c];
                m.RestPositions[4 * i + 3] = layer;
                m.Pinned[i] = pins != null && pins[i] > 0.5f ? 1 : 0;
                adjacency[i] = new SortedSet<uint> { (uint)i };
            }
            var lookup = new Dictionary<ulong, Edge>();
            var ordered = new List<Edge>();
            double edgeSum = 0;
            for (int fi = 0; fi < f; fi++)
            {
                uint a = triangles[fi * 3], b = triangles[fi * 3 + 1], c = triangles[fi * 3 + 2];
                m.Faces[fi * 4] = a; m.Faces[fi * 4 + 1] = b; m.Faces[fi * 4 + 2] = c;
                V e0 = At(xyz, b) - At(xyz, a), e1 = At(xyz, c) - At(xyz, a);
                double l = e0.Length;
                double projection = V.Dot(e1, e0 * (l > 1e-9 ? 1 / l : 0));
                double h = (e1 - e0 * (l > 1e-9 ? projection / l : 0)).Length;
                double area = 0.5 * l * h;
                if (l <= 1e-8 || h <= 1e-8) throw new ArgumentException("Degenerate triangles are not supported.");
                m.FaceArea[fi] = (float)area;
                m.FaceDmInverse[fi * 4] = (float)(1 / l);
                m.FaceDmInverse[fi * 4 + 2] = (float)(-projection / (l * h));
                m.FaceDmInverse[fi * 4 + 3] = (float)(1 / h);
                double triMass = density * area / 3;
                mass[a] = (float)(mass[a] + triMass); mass[b] = (float)(mass[b] + triMass); mass[c] = (float)(mass[c] + triMass);
                AddEdge(a, b, c); AddEdge(b, c, a); AddEdge(c, a, b);
                void AddEdge(uint u, uint v, uint opposite)
                {
                    adjacency[u].Add(v); adjacency[v].Add(u);
                    uint lo = Math.Min(u, v), hi = Math.Max(u, v);
                    ulong key = ((ulong)lo << 32) | hi;
                    if (!lookup.TryGetValue(key, out Edge edge))
                    {
                        edge = new Edge { A = lo, B = hi }; lookup.Add(key, edge); ordered.Add(edge);
                        edgeSum += (At(xyz, hi) - At(xyz, lo)).Length;
                    }
                    edge.Uses.Add((opposite, area));
                }
            }
            double averageMass = 0;
            foreach (float v in mass) averageMass += v;
            averageMass = Math.Max(averageMass / n, 1e-4);
            for (int i = 0; i < n; i++) m.Positions[4 * i + 3] = (float)Math.Max(mass[i], averageMass * 0.2);
            var edges = new List<uint>(); var hinges = new List<uint>(); var weights = new List<float>();
            foreach (Edge e in ordered)
            {
                edges.Add(e.A); edges.Add(e.B);
                if (e.Uses.Count != 2) continue;
                double length = (At(xyz, e.B) - At(xyz, e.A)).Length;
                hinges.Add(e.Uses[0].Opposite); hinges.Add(e.Uses[1].Opposite); hinges.Add(e.A); hinges.Add(e.B);
                weights.Add((float)(bending * 3 * length * length / Math.Max(e.Uses[0].Area + e.Uses[1].Area, 1e-8)));
            }
            m.Edges = edges.ToArray(); m.Hinges = hinges.ToArray(); m.HingeWeight = weights.ToArray();
            (m.Row, m.Neighbors) = Csr(adjacency);
            m.Coarse = Cluster(n, m.Row, m.Neighbors, clusterSize);
            m.Super = Cluster(m.Coarse.InverseSize.Length, m.Coarse.Row, m.Coarse.Neighbors, clusterSize);
            double averageEdge = ordered.Count > 0 ? edgeSum / ordered.Count : 0.04;
            m.AverageEdge = (float)averageEdge; m.RestExclusionRadiusSquared = (float)Math.Pow(averageEdge * 2.35, 2);
            return m;
        }

        private static (uint[] Row, uint[] Neighbors) Csr(SortedSet<uint>[] adjacency)
        {
            var row = new uint[adjacency.Length + 1]; var neighbors = new List<uint>();
            for (int i = 0; i < adjacency.Length; i++) { row[i] = (uint)neighbors.Count; neighbors.AddRange(adjacency[i]); }
            row[adjacency.Length] = (uint)neighbors.Count; return (row, neighbors.ToArray());
        }

        public static CoarseGraph Cluster(int count, uint[] row, uint[] neighbors, int targetSize)
        {
            if (targetSize < 1 || row.Length != count + 1) throw new ArgumentException("Invalid cluster graph.");
            var id = new uint[count]; for (int i = 0; i < count; i++) id[i] = uint.MaxValue;
            var inverse = new List<float>(); var queue = new int[count];
            for (int seed = 0; seed < count; seed++)
            {
                if (id[seed] != uint.MaxValue) continue;
                uint cid = (uint)inverse.Count; int head = 0, tail = 0, size = 1;
                id[seed] = cid; queue[tail++] = seed;
                while (head < tail && size < targetSize)
                {
                    int u = queue[head++];
                    for (uint k = row[u]; k < row[u + 1] && size < targetSize; k++)
                    {
                        uint nb = neighbors[k]; if (id[nb] != uint.MaxValue) continue;
                        id[nb] = cid; queue[tail++] = (int)nb; size++;
                    }
                }
                inverse.Add(1f / size);
            }
            var coarse = new SortedSet<uint>[inverse.Count];
            for (int c = 0; c < coarse.Length; c++) coarse[c] = new SortedSet<uint> { (uint)c };
            for (int u = 0; u < count; u++) for (uint k = row[u]; k < row[u + 1]; k++)
            { uint cu = id[u], cv = id[neighbors[k]]; coarse[cu].Add(cv); coarse[cv].Add(cu); }
            var csr = Csr(coarse);
            return new CoarseGraph { ClusterId = id, InverseSize = inverse.ToArray(), Row = csr.Row, Neighbors = csr.Neighbors };
        }
    }
}
