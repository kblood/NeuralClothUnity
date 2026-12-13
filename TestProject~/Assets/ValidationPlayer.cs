// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using NeuralCloth.Samples;

[DefaultExecutionOrder(-1000)]
public sealed class ValidationPlayer : MonoBehaviour
{
    private readonly System.Collections.Generic.List<string> errors = new System.Collections.Generic.List<string>();
    private string activeOutput;
    private Action afterUpdate;
    private Vector3 previousCentre;
    public void AfterClothUpdate()
    {
        var simulation=GetComponent<ClothDemo>().Simulation;
        if(simulation && simulation.colliders.Length>0)
        {
            if(afterUpdate!=null){var action=afterUpdate;afterUpdate=null;action();}
            previousCentre=simulation.colliders[0].transform.TransformPoint(simulation.colliders[0].center);
        }
    }
    private void CaptureError(string condition,string trace,LogType type)
    {
        if ((type!=LogType.Exception&&type!=LogType.Error)||errors.Count>=10) return;
        errors.Add(condition);try{File.AppendAllText(Path.Combine(activeOutput,"error.txt"),condition+"\n");}catch{}
        Application.Quit(1);
    }
    private static void CaptureOffscreen(string output)
    {
        var cameras=Camera.allCameras;if(cameras.Length==0)throw new Exception("No validation camera");
        var target=new RenderTexture(900,900,24,RenderTextureFormat.ARGB32);
        if(!target.Create())throw new Exception("Offscreen render texture creation failed");
        var previous=RenderTexture.active;Texture2D pixels=null;
        try
        {
            var request=new UnityEngine.Rendering.RenderPipeline.StandardRequest {destination=target};
            if(!UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cameras[0],request))throw new Exception("URP StandardRequest is unavailable");
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cameras[0],request);
            RenderTexture.active=target;pixels=new Texture2D(900,900,TextureFormat.RGB24,false);
            pixels.ReadPixels(new Rect(0,0,900,900),0,0);pixels.Apply();
            File.WriteAllBytes(Path.Combine(output,"component.png"),pixels.EncodeToPNG());
        }
        finally{RenderTexture.active=previous;if(pixels)Destroy(pixels);target.Release();Destroy(target);}
    }
    [Serializable] private sealed class Result
    {
        public string backend, reason, gpu, graphicsApi;
        public long gpuBufferBytes;
        public int frames;
        public bool restoredSourceRenderer;
        public long buffersAfterDisable;
    }
    private IEnumerator Start()
    {
        Application.runInBackground = true; Application.targetFrameRate = 60;
        var args = Environment.GetCommandLineArgs(); int oi = Array.IndexOf(args, "--output");
        if (oi < 0) yield break;
        string output = args[oi + 1]; Directory.CreateDirectory(output);
        activeOutput = output;
        if (Array.IndexOf(args, "--off") >= 0) GetComponent<ClothDemo>().quality = NeuralCloth.ClothQuality.Off;
        Application.logMessageReceived += CaptureError;
        if (Array.IndexOf(args, "--conformance") >= 0)
        {
            GetComponent<ClothDemo>().enabled = false;
            try { ConformancePlayer.Run(output); if(errors.Count>0)throw new Exception(string.Join("\n",errors)); Application.Quit(0); }
            catch(Exception e) { File.WriteAllText(Path.Combine(output,"error.txt"),e.ToString()); Debug.LogException(e); Application.Quit(1); }
            yield break;
        }
        if (Array.IndexOf(args, "--parity") >= 0)
        {
            GetComponent<ClothDemo>().enabled = false;
            try { ParityPlayer.Run(output); if(errors.Count>0)throw new Exception(string.Join("\n",errors)); Application.Quit(0); }
            catch (Exception e) { Debug.LogException(e); File.WriteAllText(Path.Combine(output, "error.txt"), e.Message); Application.Quit(1); }
            yield break;
        }
        yield return null;
        var demo = GetComponent<ClothDemo>();
        for (int i = 0; i < 180; i++) { if(errors.Count>0){File.WriteAllText(Path.Combine(output,"error.txt"),string.Join("\n",errors));Application.Quit(1);yield break;}yield return null; }
        var sim = demo.Simulation;
        var result = new Result { backend = sim.Backend.ToString(), reason = sim.FallbackReason,
            gpu = SystemInfo.graphicsDeviceName, graphicsApi = SystemInfo.graphicsDeviceType.ToString(), gpuBufferBytes = sim.BufferBytes, frames = 180 };
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            if(sim.Backend==NeuralCloth.ClothBackend.TinyNedoV3)
                File.WriteAllText(Path.Combine(output,"contact-before-late-update.json"),JsonUtility.ToJson(ContactProbe.Measure(sim,previousCentre),true));
            bool captured=false;
            afterUpdate=()=>{
                if(sim.Backend==NeuralCloth.ClothBackend.TinyNedoV3)
                    File.WriteAllText(Path.Combine(output,"contact.json"),JsonUtility.ToJson(ContactProbe.Measure(sim,previousCentre),true));
                CaptureOffscreen(output);captured=true;
            };
            while(!captured)yield return null;
        }
        var source = sim.GetComponent<Renderer>(); sim.enabled = false; yield return null;
        result.restoredSourceRenderer = source.enabled; result.buffersAfterDisable = sim.BufferBytes;
        File.WriteAllText(Path.Combine(output, "component.json"), JsonUtility.ToJson(result, true));
        var expected = Array.IndexOf(args,"--off")>=0 ? NeuralCloth.ClothBackend.Skinned : NeuralCloth.Unity.GpuCloth.Supported ? NeuralCloth.ClothBackend.TinyNedoV3 : NeuralCloth.ClothBackend.CpuFallback;
        Application.Quit(result.backend == expected.ToString() && result.restoredSourceRenderer && result.buffersAfterDisable == 0 ? 0 : 2);
    }
    private void OnDestroy() => Application.logMessageReceived -= CaptureError;
}
