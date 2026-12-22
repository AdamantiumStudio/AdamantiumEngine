using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Effects;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>What effects are bound to on WebGPU: a sampler state finds its sampler once, when it is bound.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuResourceLinker(WebGpuSamplers samplers) : EffectResourceLinker
{
    protected override void Bound(ResourceInfo<SamplerState> sampler) =>
        sampler.Handle = samplers.SamplerOf(sampler.Resource.Description);

    protected override void Bound(ResourceInfo<Texture> texture)
    {
    }

    protected override void Bound(ResourceInfo<Buffer> buffer)
    {
    }
}
