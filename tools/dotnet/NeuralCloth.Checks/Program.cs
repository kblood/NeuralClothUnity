// SPDX-License-Identifier: Apache-2.0
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using NeuralCloth;

internal static class Program
{
    private static int assertions;
    private static void Check(bool valid, string message) { assertions++; if (!valid) throw new Exception(message); }
    private static float[] Floats(JsonElement e) => e.EnumerateArray().Select(v => v.GetSingle()).ToArray();
    private static uint[] UInts(JsonElement e) => e.EnumerateArray().Select(v => v.GetUInt32()).ToArray();
    private static void Equal(uint[] actual, JsonElement expected, string name) => Check(actual.SequenceEqual(UInts(expected)), name);
    private static void Near(float[] actual, JsonElement expected, string name)
    {
        var values = Floats(expected); Check(actual.Length == values.Length, name + " length");
        for (int i = 0; i < actual.Length; i++)
            Check(Math.Abs(actual[i] - values[i]) <= 2e-7f + 1e-6f * Math.Abs(values[i]), name + " [" + i + "]");
    }
    private static void MustThrow(Action action)
    {
        try { action(); } catch (ArgumentException) { assertions++; return; }
        throw new Exception("Malformed data was accepted");
    }
    private static int Main(string[] args)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(args.Length > 0 ? args[0] : "Tests/Reference/mesh.json"));
        foreach (var c in json.RootElement.EnumerateArray())
        {
            var m = ClothMeshBuilder.Build(Floats(c.GetProperty("positions")), UInts(c.GetProperty("indices")), Floats(c.GetProperty("pins")));
            var e = c.GetProperty("expected");
            Near(m.Positions, e.GetProperty("positions"), "positions/mass"); Near(m.RestPositions, e.GetProperty("restPos"), "rest");
            Near(m.Pinned, e.GetProperty("pinned"), "pins"); Near(m.FaceDmInverse, e.GetProperty("faceDmInv"), "Dm inverse");
            Near(m.FaceArea, e.GetProperty("faceArea"), "face area"); Near(m.HingeWeight, e.GetProperty("hingeWeight"), "hinge weights");
            Equal(m.Faces, e.GetProperty("faces"), "faces"); Equal(m.Hinges, e.GetProperty("hinges"), "hinges"); Equal(m.Edges, e.GetProperty("edges"), "edges");
            Equal(m.Row, e.GetProperty("csrRowPtr"), "fine row"); Equal(m.Neighbors, e.GetProperty("csrNeighbors"), "fine neighbors");
            Equal(m.Coarse.ClusterId, e.GetProperty("clusterId"), "clusters"); Near(m.Coarse.InverseSize, e.GetProperty("clusterInvSize"), "cluster inverse");
            Equal(m.Coarse.Row, e.GetProperty("coarseRowPtr"), "coarse row"); Equal(m.Coarse.Neighbors, e.GetProperty("coarseNeighbors"), "coarse neighbors");
            Equal(m.Super.ClusterId, e.GetProperty("superId"), "supers"); Near(m.Super.InverseSize, e.GetProperty("superInvSize"), "super inverse");
            Equal(m.Super.Row, e.GetProperty("superRowPtr"), "super row"); Equal(m.Super.Neighbors, e.GetProperty("superNeighbors"), "super neighbors");
            Console.WriteLine("PASS reference " + c.GetProperty("name").GetString());
        }
        MustThrow(() => ClothMeshBuilder.Build(new float[] { 0, 0, 0 }, new uint[] { 0, 1, 2 }));
        MustThrow(() => ClothMeshBuilder.Build(new float[9], new uint[] { 0, 1, 2 }));
        MustThrow(() => ClothMeshBuilder.Build(new float[] { 0, 0, 0, 1, 0, 0, 0, float.NaN, 0 }, new uint[] { 0, 1, 2 }));
        using var dispatch = JsonDocument.Parse(File.ReadAllText("Tests/Reference/dispatch.json"));
        foreach (var c in dispatch.RootElement.EnumerateArray())
        {
            var p = c.GetProperty("plan");
            int Int(string k) => p.GetProperty(k).GetInt32();
            var actual = DispatchPlan.Build(Int("verts"), Int("faces"), Int("hinges"), Int("edges"), Int("clusters"),
                Int("supers"), Int("buckets"), Int("substeps"), Int("iterations"), p.GetProperty("enableEE").GetBoolean());
            var expected = c.GetProperty("commands").EnumerateArray().ToArray();
            Check(actual.Count == expected.Length, "dispatch count");
            for (int i = 0; i < actual.Count; i++)
            {
                Check(actual[i].Stage == expected[i].GetProperty("stage").GetString(), "stage order " + i);
                Check(actual[i].Workgroups == expected[i].GetProperty("workgroups").GetInt32(), "workgroups " + i);
                Check(actual[i].Indirect == expected[i].GetProperty("indirect").GetString(), "indirect buffer " + i);
                Check(actual[i].Offset == expected[i].GetProperty("offset").GetInt32(), "indirect offset " + i);
            }
            Console.WriteLine("PASS dispatch reference, EE=" + p.GetProperty("enableEE"));
        }
        Check(QualityPreset.Select(ClothQuality.High, false, true, true) == ClothBackend.CpuFallback, "no-compute fallback");
        Check(QualityPreset.Select(ClothQuality.High, true, false, false) == ClothBackend.Skinned, "unsupported kernels fallback");
        Check(QualityPreset.Select(ClothQuality.Off, true, true, true) == ClothBackend.Skinned, "off");
        Check(QualityPreset.Select(ClothQuality.High, true, true, true) == ClothBackend.TinyNedoV3, "v3 selection");
        var clock = new FixedStepClock(); Check(clock.Advance(1.0 / 120) == 0, "half step"); Check(clock.Advance(1.0 / 120) == 1, "accumulated step");
        Check(clock.Advance(10) == 4 && clock.DroppedSeconds > 9, "bounded hitch"); clock.Reset(); Check(clock.Advance(0) == 0, "reset");
        Console.WriteLine("PASS " + assertions + " assertions (float tolerance abs 2e-7 + rel 1e-6; integer topology exact)");
        return 0;
    }
}
