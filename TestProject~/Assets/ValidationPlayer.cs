// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using NeuralCloth.Samples;

[DefaultExecutionOrder(-1000)]
public sealed class ValidationPlayer : MonoBehaviour
{
    [Serializable] private sealed class Result
    {
        public string backend, reason, gpu, graphicsApi;
        public long gpuBufferBytes;
        public int frames;
    }
    private IEnumerator Start()
    {
        Application.runInBackground = true; Application.targetFrameRate = 60;
        var args = Environment.GetCommandLineArgs(); int oi = Array.IndexOf(args, "--output");
        if (oi < 0) yield break;
        string output = args[oi + 1]; Directory.CreateDirectory(output);
        if (Array.IndexOf(args, "--parity") >= 0)
        {
            GetComponent<ClothDemo>().enabled = false;
            try { ParityPlayer.Run(output); Application.Quit(0); }
            catch (Exception e) { Debug.LogException(e); File.WriteAllText(Path.Combine(output, "error.txt"), e.Message); Application.Quit(1); }
            yield break;
        }
        yield return null;
        var demo = GetComponent<ClothDemo>();
        for (int i = 0; i < 180; i++) yield return null;
        var sim = demo.Simulation;
        var result = new Result { backend = sim.Backend.ToString(), reason = sim.FallbackReason,
            gpu = SystemInfo.graphicsDeviceName, graphicsApi = SystemInfo.graphicsDeviceType.ToString(), gpuBufferBytes = sim.BufferBytes, frames = 180 };
        File.WriteAllText(Path.Combine(output, "component.json"), JsonUtility.ToJson(result, true));
        yield return new WaitForEndOfFrame();
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, "component.png"), image.EncodeToPNG()); Destroy(image);
        Application.Quit(sim.Backend == NeuralCloth.ClothBackend.TinyNedoV3 ? 0 : 2);
    }
}
