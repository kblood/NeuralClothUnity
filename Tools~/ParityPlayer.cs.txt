// SPDX-License-Identifier: Apache-2.0
// Staging source: copy into the independent project after its current editor job ends.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using NeuralCloth;
using NeuralCloth.Unity;

public static class ParityPlayer
{
    [Serializable] public sealed class Fixture { public float[] positions, pins; public uint[] indices; }
    [Serializable] public sealed class Sample { public int frame; public float[] positions; }
    [Serializable] public sealed class Result
    {
        public string fixture = "curved", precision = "FP32", graphicsApi, gpu;
        public long gpuBufferBytes;
        public Sample[] samples;
        public double[] synchronizedStepMs;
    }
    public static void Run(string output)
    {
        var fixture = JsonUtility.FromJson<Fixture>(Resources.Load<TextAsset>("parity-input").text);
        var mesh = ClothMeshBuilder.Build(fixture.positions, fixture.indices, fixture.pins);
        var targets = (float[])fixture.positions.Clone();
        using var gpu = new GpuCloth(mesh);
        gpu.SetCapsules(new[] { new CapsuleInput(new Vector3(.5f, .65f, 0), new Vector3(.5f, 1.05f, 0), .17f, Vector3.zero) });
        var settings = new SimulationSettings();
        var samples = new List<Sample>(); var times = new List<double>(); var xyzw = new float[mesh.VertexCount * 4];
        for (int frame = 1; frame <= 120; frame++)
        {
            float shift = (float)(.025 * Math.Sin(frame * .05));
            Array.Copy(fixture.positions, targets, targets.Length);
            for (int i = 0; i < mesh.VertexCount; i++) targets[3 * i] += shift;
            gpu.SetPins(targets);
            var watch = Stopwatch.StartNew(); gpu.Step(1f / 60, ClothQuality.High, settings);
            gpu.ReadPositions(xyzw); watch.Stop();
            if (frame > 30) times.Add(watch.Elapsed.TotalMilliseconds);
            if (frame == 1 || frame == 30 || frame == 120) samples.Add(new Sample { frame = frame, positions = (float[])xyzw.Clone() });
            foreach (float v in xyzw) if (float.IsNaN(v) || float.IsInfinity(v)) throw new Exception("Nonfinite Unity simulation");
        }
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "unity-fp32.json"), JsonUtility.ToJson(new Result { samples = samples.ToArray(),
            synchronizedStepMs = times.ToArray(), gpuBufferBytes = gpu.BufferBytes, graphicsApi = SystemInfo.graphicsDeviceType.ToString(), gpu = SystemInfo.graphicsDeviceName }, true));
    }
}
