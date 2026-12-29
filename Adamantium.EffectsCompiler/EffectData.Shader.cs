using System.Collections.Generic;
using MessagePack;

namespace Adamantium.EffectsCompiler;

public sealed partial class EffectData
{
    /// <summary>A compiled shader: an entry point at its stage, its SPIR-V, and the constant buffers and resources it
    /// reads.</summary>
    [MessagePackObject]
    public sealed class Shader
    {
        /// <summary>The name the shader goes by; null for none.</summary>
        [Key(0)]
        public string Name;

        /// <summary>The entry point the SPIR-V keeps its name for.</summary>
        [Key(1)]
        public string EntryPoint;

        /// <summary>The stage the shader runs at.</summary>
        [Key(2)]
        public EffectStage Stage;

        /// <summary>What the bytecode was compiled to: <see cref="EffectCompiler.SpirvProfile"/>; null with no SPIR-V.</summary>
        [Key(3)]
        public string Level;

        /// <summary>The SPIR-V; null when the effect was not compiled for <see cref="EffectTargets.Spirv"/>.</summary>
        [Key(4)]
        public byte[] Bytecode;

        /// <summary>The constant buffers the shader reads.</summary>
        [Key(5)]
        public List<ConstantBuffer> ConstantBuffers = [];

        /// <summary>The resources the shader reads or writes.</summary>
        [Key(6)]
        public List<ResourceParameter> ResourceParameters = [];

        /// <summary>How many control points a hull shader reads a patch of, built-in inputs included; 0 for another
        /// stage, or a hull shader with no input per control point.</summary>
        [Key(7)]
        public uint InputPatchSize;

        /// <summary>The same entry point in WGSL, laid out as the SPIR-V's parameters; null without <see cref="EffectTargets.Wgsl"/>.</summary>
        [Key(8)]
        public string Wgsl;

        /// <summary>The resources the shader reads in WGSL, which are numbered as WGSL numbers them.</summary>
        [Key(11)]
        public List<WgslResource> WgslResources = [];

        /// <summary>How many color targets a pixel shader writes in WGSL.</summary>
        [Key(12)]
        public uint WgslColorCount;

        public override string ToString() => $"{Stage} shader '{EntryPoint}' {Level}";
    }
}
