using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The samplers of a graphics card, one for each description met.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuSamplers(GpuDevice device) : IDisposable
{
    private readonly Dictionary<SamplerDescription, GpuSampler> _made = [];

    /// <summary>The sampler of <paramref name="description"/>, made the first time.</summary>
    public GpuSampler SamplerOf(SamplerDescription description)
    {
        if (!_made.TryGetValue(description, out var sampler))
        {
            sampler = Create(description);
            _made.Add(description, sampler);
        }

        return sampler;
    }

    public void Dispose()
    {
        foreach (var sampler in _made.Values)
        {
            sampler.Dispose();
        }

        _made.Clear();
    }

    private static GpuFilterMode FilterOf(TextureFilter filter) =>
        filter == TextureFilter.Linear ? GpuFilterMode.Linear : GpuFilterMode.Nearest;

    private static GpuAddressMode AddressOf(TextureAddressMode mode) => mode switch
    {
        TextureAddressMode.Repeat => GpuAddressMode.Repeat,
        TextureAddressMode.MirroredRepeat => GpuAddressMode.MirrorRepeat,

        // WebGPU has neither a border nor a single mirror: the edge is the nearest to both.
        _ => GpuAddressMode.ClampToEdge
    };

    private GpuSampler Create(SamplerDescription description)
    {
        // An anisotropic sampler is linear in every filter.
        var isLinear = description is
        {
            MagFilter: TextureFilter.Linear, MinFilter: TextureFilter.Linear, MipmapFilter: TextureFilter.Linear
        };
        return device.CreateSampler(new GpuSamplerDescriptor
        {
            AddressModeU = AddressOf(description.AddressModeU),
            AddressModeV = AddressOf(description.AddressModeV),
            AddressModeW = AddressOf(description.AddressModeW),
            MagFilter = FilterOf(description.MagFilter),
            MinFilter = FilterOf(description.MinFilter),
            MipmapFilter = description.MipmapFilter == TextureFilter.Linear
                ? GpuMipmapFilterMode.Linear
                : GpuMipmapFilterMode.Nearest,
            LodMinClamp = Math.Max(0, description.MinLod),
            LodMaxClamp = Math.Max(Math.Max(0, description.MinLod), description.MaxLod),
            Compare = description.CompareEnabled ? (GpuCompareFunction)description.CompareFunction : null,
            MaxAnisotropy = description.AnisotropyEnabled && isLinear
                ? (uint)Math.Clamp(description.MaxAnisotropy, 1, 16)
                : 1
        });
    }
}
