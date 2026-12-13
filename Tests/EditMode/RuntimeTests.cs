// SPDX-License-Identifier: Apache-2.0
using System;
using System.Linq;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using NeuralCloth.Unity;

namespace NeuralCloth.Tests
{
    public sealed class RuntimeTests
    {
        [Test] public void ComputeAssetsImportAndDeclareExpectedKernels()
        {
            foreach (var group in GeneratedBindings.Passes.GroupBy(p => p.Module))
            {
                var shader = Resources.Load<ComputeShader>("NeuralCloth/Shaders/" + group.Key);
                Assert.That(shader, Is.Not.Null, group.Key);
                var errors = ShaderUtil.GetComputeShaderMessages(shader).Where(m => m.severity.ToString() == "Error").ToArray();
                Assert.That(errors, Is.Empty, group.Key + ": " + string.Join(";", errors.Select(e => e.message)));
                // -nographics uses Unity's Null backend, for which HasKernel always returns false.
                // Import/pragma checks run here; compiled kernels and dispatch are a player GPU gate.
                string text = File.ReadAllText(AssetDatabase.GetAssetPath(shader));
                foreach (var spec in group)
                {
                    Assert.That(text, Does.Contain("#pragma kernel " + spec.Entry), group.Key + "/" + spec.Entry);
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && SystemInfo.supportsComputeShaders)
                        Assert.That(shader.HasKernel(spec.Entry), Is.True, spec.Entry);
                }
            }
            Assert.That(Resources.Load<TextAsset>("NeuralCloth/Weights").bytes.Length, Is.EqualTo(13384 * 4));
        }
        [Test] public void InvalidInputAndFallbackBudgetAreExplicit()
        {
            Assert.Throws<ArgumentException>(() => ClothMeshBuilder.Build(new float[] { 0, 0, float.NaN, 1, 0, 0, 0, 1, 0 }, new uint[] { 0, 1, 2 }));
            Assert.That(QualityPreset.Select(ClothQuality.High, false, false, true), Is.EqualTo(ClothBackend.CpuFallback));
            Assert.That(QualityPreset.Select(ClothQuality.High, false, false, false), Is.EqualTo(ClothBackend.Skinned));
            Assert.That(QualityPreset.Select(ClothQuality.Off, true, true, true), Is.EqualTo(ClothBackend.Skinned));
            var clock = new FixedStepClock(); Assert.That(clock.Advance(10), Is.EqualTo(4)); Assert.That(clock.DroppedSeconds, Is.GreaterThan(9));
        }
    }
}
