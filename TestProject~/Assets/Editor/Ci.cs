// SPDX-License-Identifier: Apache-2.0
// Namespace is a compatibility entry point for the shared editor runner's allow-list.
// It contains no OpenCity code or dependency.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using NeuralCloth.Samples;

namespace OpenCity.EditorTools
{
    public static class Ci
    {
        private static T SaveAsset<T>(T asset, string assetPath, string path) where T:ScriptableObject
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            if (!script) throw new Exception("Missing render-pipeline script: " + path);
            if (script.GetClass() == null) throw new Exception("Render script has no class; prepare an external validation project: " + path);
            AssetDatabase.CreateAsset(asset, assetPath); AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<T>(assetPath);
        }
        public static void BuildWindows()
        {
            try
            {
                Directory.CreateDirectory("Assets/Generated");
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                renderer = SaveAsset(renderer, "Assets/Generated/Renderer.asset", "Packages/com.unity.render-pipelines.universal/Runtime/UniversalRendererData.cs");
                var pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline = SaveAsset(pipeline, "Assets/Generated/Pipeline.asset", "Packages/com.unity.render-pipelines.universal/Runtime/Data/UniversalRenderPipelineAsset.cs");
                var globalType = typeof(UniversalRenderPipeline).Assembly.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineGlobalSettings", true);
                var global = (RenderPipelineGlobalSettings)ScriptableObject.CreateInstance(globalType);
                global = SaveAsset(global, "Assets/Generated/GlobalSettings.asset", "Packages/com.unity.render-pipelines.universal/Runtime/UniversalRenderPipelineGlobalSettings.cs");
                globalType.GetMethod("Initialize").Invoke(global, new object[] { null });
                UnityEditor.Rendering.EditorGraphicsSettings.SetRenderPipelineGlobalSettingsAsset(typeof(UniversalRenderPipeline), global);
                GraphicsSettings.defaultRenderPipeline = pipeline; QualitySettings.renderPipeline = pipeline;
                int originalQuality = QualitySettings.GetQualityLevel();
                for (int q=0; q<QualitySettings.names.Length; q++) { QualitySettings.SetQualityLevel(q, false); QualitySettings.renderPipeline = pipeline; }
                QualitySettings.SetQualityLevel(originalQuality, false);
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D12 });
                PlayerSettings.runInBackground = true;
                PlayerSettings.companyName = "kblood"; PlayerSettings.productName = "NeuralClothValidation";
                PlayerSettings.defaultScreenWidth = 900; PlayerSettings.defaultScreenHeight = 900;
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                const string importedScene="Assets/ImportedSample/ClothAndCapsules.unity";
                var scene = File.Exists(importedScene) ? EditorSceneManager.OpenScene(importedScene) : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = UnityEngine.Object.FindFirstObjectByType<Camera>();
                if(!camera)
                {
                    camera = new GameObject("Camera").AddComponent<Camera>();
                    camera.transform.position = new Vector3(1.35f, 1.3f, 1.85f); camera.transform.LookAt(new Vector3(0, 1.0f, 0));
                    camera.orthographic = true; camera.orthographicSize = 1.0f;
                    camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.65f, 0.7f, 0.76f);
                }
                if(!camera.GetComponent<UniversalAdditionalCameraData>())camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
                var sample=UnityEngine.Object.FindFirstObjectByType<ClothDemo>();
                if(!sample){sample=new GameObject("CC0 sample").AddComponent<ClothDemo>();}
                var demo=sample.gameObject;
                demo.AddComponent<ValidationPlayer>();
                demo.AddComponent<ValidationCapture>();
                EditorSceneManager.SaveScene(scene, "Assets/Generated/Demo.unity");
                AssetDatabase.SaveAssets();
                var args = Environment.GetCommandLineArgs(); int outIndex = Array.IndexOf(args, "--out");
                string output = outIndex >= 0 ? args[outIndex + 1] : "Builds/win64";
                Directory.CreateDirectory(output);
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Generated/Demo.unity" },
                    locationPathName = Path.Combine(output, "NeuralCloth.exe"), target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
                if (report.summary.result != BuildResult.Succeeded) throw new Exception("Player build failed: " + report.summary.result);
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
