// SPDX-License-Identifier: Apache-2.0
namespace NeuralCloth
{
    public readonly struct BindingSpec
    {
        public readonly string ShaderName, BufferName;
        public readonly bool Constant;
        public BindingSpec(string shaderName, string bufferName, bool constant)
        { ShaderName = shaderName; BufferName = bufferName; Constant = constant; }
    }
    public sealed class PassSpec
    {
        public readonly string Stage, Module, Entry;
        public readonly BindingSpec[] Bindings;
        public PassSpec(string stage, string module, string entry, BindingSpec[] bindings)
        { Stage = stage; Module = module; Entry = entry; Bindings = bindings; }
    }
}
