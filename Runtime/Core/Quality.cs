// SPDX-License-Identifier: Apache-2.0
using System;

namespace NeuralCloth
{
    public enum ClothQuality { Off, Low, Medium, High }
    public enum ClothBackend { Skinned, CpuFallback, TinyNedoV3 }

    public readonly struct QualityPreset
    {
        public readonly int Substeps, Iterations;
        public QualityPreset(int substeps, int iterations) { Substeps = substeps; Iterations = iterations; }
        public static QualityPreset For(ClothQuality quality) => quality switch
        {
            ClothQuality.Medium => new QualityPreset(1, 4),
            ClothQuality.High => new QualityPreset(2, 8),
            _ => new QualityPreset(0, 0),
        };
        public static ClothBackend Select(ClothQuality quality, bool computeSupported, bool kernelsSupported, bool fallbackAvailable)
        {
            if (quality == ClothQuality.Off) return ClothBackend.Skinned;
            if (quality >= ClothQuality.Medium && computeSupported && kernelsSupported) return ClothBackend.TinyNedoV3;
            return fallbackAvailable ? ClothBackend.CpuFallback : ClothBackend.Skinned;
        }
    }

    /// <summary>Bounded fixed-step budget; a hitch never creates an unbounded physics backlog.</summary>
    public sealed class FixedStepClock
    {
        public readonly double StepSeconds;
        public readonly int MaxSteps;
        public double DroppedSeconds { get; private set; }
        private double remainder;
        public FixedStepClock(double stepSeconds = 1.0 / 60, int maxSteps = 4)
        {
            if (double.IsNaN(stepSeconds) || double.IsInfinity(stepSeconds) || stepSeconds <= 0 || maxSteps < 1)
                throw new ArgumentOutOfRangeException();
            StepSeconds = stepSeconds; MaxSteps = maxSteps;
        }
        public int Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            double total = remainder + seconds;
            int steps = (int)Math.Min(Math.Floor((total + 1e-12) / StepSeconds), MaxSteps);
            double left = Math.Max(0, total - steps * StepSeconds);
            remainder = left % StepSeconds;
            DroppedSeconds += left - remainder;
            return steps;
        }
        public void Reset() { remainder = 0; DroppedSeconds = 0; }
    }
}
