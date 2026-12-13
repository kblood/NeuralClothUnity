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
        public static void BuildWindows()
        {
            try
            {
                Directory.CreateDirectory("Assets/Generated");
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, "Assets/Generated/Renderer.asset");
                var pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, "Assets/Generated/Pipeline.asset");
                GraphicsSettings.defaultRenderPipeline = pipeline; QualitySettings.renderPipeline = pipeline;
                PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
                PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D12 });
                PlayerSettings.runInBackground = true;
                PlayerSettings.companyName = "kblood"; PlayerSettings.productName = "NeuralClothValidation";
                PlayerSettings.defaultScreenWidth = 900; PlayerSettings.defaultScreenHeight = 900;
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = new GameObject("Camera").AddComponent<Camera>();
                camera.transform.position = new Vector3(2, 1.4f, 3); camera.transform.LookAt(new Vector3(0, 0.9f, 0));
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.1f, 0.12f, 0.16f);
                var demo = new GameObject("CC0 sample"); demo.AddComponent<ClothDemo>();
                demo.AddComponent<ValidationPlayer>();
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
