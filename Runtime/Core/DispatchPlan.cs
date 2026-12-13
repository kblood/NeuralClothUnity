// SPDX-License-Identifier: Apache-2.0
// Adapted from pinned TinyNeDO step_sequence.js; preserves v3, VT/EE and DAT ordering.
using System;
using System.Collections.Generic;

namespace NeuralCloth
{
    public readonly struct DispatchCommand
    {
        public readonly string Stage;
        public readonly int Workgroups;
        public readonly string Indirect;
        public readonly int Offset;
        public DispatchCommand(string stage, int groups, string indirect = "", int offset = 0)
        { Stage = stage; Workgroups = groups; Indirect = indirect; Offset = offset; }
    }

    public static class DispatchPlan
    {
        public static IReadOnlyList<DispatchCommand> Build(int vertices, int faces, int hinges, int edges,
            int clusters, int supers, int buckets, int substeps = 2, int iterations = 8, bool enableEE = true)
        {
            if (vertices < 1 || faces < 0 || hinges < 0 || edges < 0 || clusters < 1 || supers < 0 || buckets < 1 ||
                substeps < 1 || substeps > 8 || iterations < 1 || iterations > 64) throw new ArgumentOutOfRangeException();
            var commands = new List<DispatchCommand>();
            int G(int n) => (n + 63) / 64;
            void Run(string stage, int groups) { if (groups > 0) commands.Add(new DispatchCommand(stage, groups)); }
            void Indirect(string stage, int offset, string buffer = "pairs") => commands.Add(new DispatchCommand(stage, 0, buffer, offset));
            void PairBuild(string suffix, int elements, int queries)
            {
                Run("bpExtent" + suffix, G(elements)); Run("bpCount" + suffix, G(elements));
                Run("bpScan" + suffix, (buckets + 1023) / 1024); Run("bpScanAdd" + suffix, (buckets + 1023) / 1024);
                Run("bpScatter" + suffix, G(elements)); Run("bpQuery" + suffix, G(queries));
            }
            void Rebuild(string suffix, int offset)
            {
                Indirect("bpRebuildScan" + suffix, offset, "rebuild");
                Indirect("bpRebuildScanAdd" + suffix, offset + 16, "rebuild");
                Indirect("bpRebuild" + suffix, offset + 32, "rebuild");
            }
            bool ee = enableEE && edges > 0;
            void Broadphase()
            {
                Run("bpClear", G(buckets));
                if (faces > 0) PairBuild("", faces, vertices);
                if (ee) { Run("bpClearEE", G(buckets)); PairBuild("EE", edges, edges); }
                Run("bpCheck", 1);
                if (faces > 0) Rebuild("", 0);
                if (ee) Rebuild("EE", 48);
                Run("buildIndirect", 1);
            }
            int v = G(vertices), c = G(clusters);
            for (int step = 0; step < substeps; step++)
            {
                Run("prepare", v); Broadphase(); Run("datInit", v); Indirect("datVtPred", 0);
                if (ee) Indirect("datEePred", 16);
                Run("datApplyPred", v);
                for (int i = 0; i < iterations; i++)
                {
                    if (i % 4 == 0) Broadphase();
                    Run("vertexGrad", v); Run("elasticGrad", G(Math.Max(faces, hinges)));
                    if (faces > 0) Indirect("vtContactGrad", 0);
                    if (ee) Indirect("eeContactGrad", 16);
                    Run("gradResolve", v);
                    Run("nedoReduce", v); Run("nedoEncode", v); Run("nedoRestrict", v); Run("nedoCoarse1", c);
                    if (supers > 0)
                    {
                        Run("superClear", G(supers * 32)); Run("superRestrict", c);
                        Run("superHop1", G(supers)); Run("superHop2", G(supers)); Run("superProlong", c);
                    }
                    Run("nedoCoarse2", c); Run("nedoProlong", v); Run("nedoUpdate", v); Run("nedoFinish", v);
                    Run("datInit", v); Indirect("datVt", 0); if (ee) Indirect("datEe", 16);
                    Run("datApply", v); Run("datCommitScale", 1);
                }
                Run("finishStep", v);
            }
            return commands;
        }
    }
}
