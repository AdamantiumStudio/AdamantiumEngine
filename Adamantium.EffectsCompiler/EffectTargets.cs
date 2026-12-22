using System;

namespace Adamantium.EffectsCompiler;

/// <summary>What an effect's shaders are compiled to; SPIR-V is compiled for reflection either way.</summary>
[Flags]
public enum EffectTargets
{
    /// <summary>SPIR-V for Vulkan, kept in <see cref="EffectData.Shader.Bytecode"/>.</summary>
    Spirv = 1,

    /// <summary>WGSL for WebGPU, kept in <see cref="EffectData.Shader.Wgsl"/>; the source sees <c>ADAMANTIUM_WGSL</c> defined.</summary>
    Wgsl = 2,

    /// <summary>The Metal Shading Language, kept in <see cref="EffectData.Shader.Metal"/>; the source sees <c>ADAMANTIUM_METAL</c> defined.
    /// Only vertex, pixel and compute shaders have it; hull and domain ones the source hides from it.</summary>
    Metal = 4
}
