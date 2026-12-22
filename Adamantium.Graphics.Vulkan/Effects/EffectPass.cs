using System;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Effects;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan.Effects;

/// <summary>A pass on Vulkan; how its resources reach the shaders, the descriptor heap or sets, is the derived one's.</summary>
internal abstract class EffectPass : EffectPassBase<EffectPassShaders>
{
    private protected readonly VulkanGraphicsDevice graphicsDevice;

    private protected EffectPass(VulkanGraphicsDevice device, Effect effect, EffectTechnique technique,
        EffectData.Pass pass, string name)
        : base(device, effect, technique, pass, name)
    {
        graphicsDevice = device;
    }

    private protected DynamicBufferPool CurrentBufferPool => graphicsDevice.CurrentBufferPool;

    private protected void BindShaders() => graphicsDevice.BindPassShaders(Shaders);

    /// <summary>The Vulkan stage an effect's <paramref name="stage"/> runs at.</summary>
    public static ShaderStageFlagBits GetShaderStage(EffectStage stage) => stage switch
    {
        EffectStage.Vertex => ShaderStageFlagBits.VertexBit,
        EffectStage.Hull => ShaderStageFlagBits.TessellationControlBit,
        EffectStage.Domain => ShaderStageFlagBits.TessellationEvaluationBit,
        EffectStage.Pixel => ShaderStageFlagBits.FragmentBit,
        EffectStage.Task => ShaderStageFlagBits.TaskBitExt,
        EffectStage.Mesh => ShaderStageFlagBits.MeshBitExt,
        EffectStage.Compute => ShaderStageFlagBits.ComputeBit,
        EffectStage.RayGeneration => ShaderStageFlagBits.RaygenBitKhr,
        EffectStage.Miss => ShaderStageFlagBits.MissBitKhr,
        EffectStage.Callable => ShaderStageFlagBits.CallableBitKhr,
        EffectStage.ClosestHit => ShaderStageFlagBits.ClosestHitBitKhr,
        EffectStage.AnyHit => ShaderStageFlagBits.AnyHitBitKhr,
        EffectStage.Intersection => ShaderStageFlagBits.IntersectionBitKhr,
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, null)
    };
}
