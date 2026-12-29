using System;

namespace Adamantium.EffectsCompiler;

/// <summary>What an effect's shaders are compiled to; SPIR-V is compiled for reflection either way.</summary>
[Flags]
public enum EffectTargets
{
    /// <summary>SPIR-V for Vulkan, stored in <see cref="EffectData.Shader.Bytecode"/>.</summary>
    Spirv = 1,

    /// <summary>WGSL for WebGPU, stored in <see cref="EffectData.Shader.Wgsl"/>; the source sees <c>ADAMANTIUM_WGSL</c> defined.</summary>
    Wgsl = 2
}
