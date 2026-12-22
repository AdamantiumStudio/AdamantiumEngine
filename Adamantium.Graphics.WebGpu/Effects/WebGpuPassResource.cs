using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>A resource of a pass and what of the effect holds it.</summary>
internal readonly record struct WebGpuPassResource(EffectData.PassResource Declared, EffectParameter Parameter,
    EffectConstantBuffer Constants);
