using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>The samplers of a graphics card, one for each description met.</summary>
internal sealed class MetalSamplers(Device device) : IDisposable
{
    private readonly Lock _sync = new();
    private readonly Dictionary<SamplerDescription, MetalSamplerState> _made = [];

    /// <summary>What a shader is given to sample as <paramref name="description"/> says.</summary>
    public ResourceID GetId(SamplerDescription description)
    {
        lock (_sync)
        {
            if (!_made.TryGetValue(description, out var sampler))
            {
                sampler = Create(description);
                _made.Add(description, sampler);
            }

            return sampler.GpuResourceID;
        }
    }

    public void Dispose()
    {
        foreach (var sampler in _made.Values)
        {
            sampler.Dispose();
        }

        _made.Clear();
    }

    private static SamplerMinMagFilter FilterOf(TextureFilter filter) =>
        filter == TextureFilter.Linear ? SamplerMinMagFilter.Linear : SamplerMinMagFilter.Nearest;

    private static SamplerAddressMode AddressOf(TextureAddressMode mode) => mode switch
    {
        TextureAddressMode.Repeat => SamplerAddressMode.Repeat,
        TextureAddressMode.MirroredRepeat => SamplerAddressMode.MirrorRepeat,
        TextureAddressMode.ClampToBorder => SamplerAddressMode.ClampToBorderColor,
        TextureAddressMode.MirrorClampToEdge => SamplerAddressMode.MirrorClampToEdge,
        _ => SamplerAddressMode.ClampToEdge
    };

    private MetalSamplerState Create(SamplerDescription description)
    {
        using var descriptor = new SamplerDescriptor
        {
            SupportArgumentBuffers = true,
            SAddressMode = AddressOf(description.AddressModeU),
            TAddressMode = AddressOf(description.AddressModeV),
            RAddressMode = AddressOf(description.AddressModeW),
            MagFilter = FilterOf(description.MagFilter),
            MinFilter = FilterOf(description.MinFilter),
            MipFilter = description.UnnormalizedCoordinates ? SamplerMipFilter.NotMipmapped
                : description.MipmapFilter == TextureFilter.Linear ? SamplerMipFilter.Linear : SamplerMipFilter.Nearest,
            NormalizedCoordinates = !description.UnnormalizedCoordinates,
            LodMinClamp = Math.Max(0, description.MinLod),
            LodMaxClamp = Math.Max(Math.Max(0, description.MinLod), description.MaxLod),
            LodBias = description.MipLodBias,
            MaxAnisotropy = description.AnisotropyEnabled ? (ulong)Math.Clamp(description.MaxAnisotropy, 1, 16) : 1,
            CompareFunction = description.CompareEnabled
                ? (MetalCompareFunction)description.CompareFunction
                : MetalCompareFunction.Never,
            BorderColor = description.BorderColor switch
            {
                SamplerBorderColor.FloatOpaqueBlack or SamplerBorderColor.IntOpaqueBlack =>
                    MetalSamplerBorderColor.OpaqueBlack,
                SamplerBorderColor.FloatOpaqueWhite or SamplerBorderColor.IntOpaqueWhite =>
                    MetalSamplerBorderColor.OpaqueWhite,
                _ => MetalSamplerBorderColor.TransparentBlack
            }
        };
        return device.NewSamplerState(descriptor);
    }
}
