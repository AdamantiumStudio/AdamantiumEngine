using Adamantium.Graphics.Core.Models;

namespace Adamantium.Graphics.Core;

/// <summary>How a sampler reads a texture, its every level by default. Equal descriptions share a sampler.</summary>
public sealed record SamplerDescription
{
    public TextureFilter MagFilter { get; init; }

    public TextureFilter MinFilter { get; init; }

    public TextureFilter MipmapFilter { get; init; }

    public TextureAddressMode AddressModeU { get; init; }

    public TextureAddressMode AddressModeV { get; init; }

    public TextureAddressMode AddressModeW { get; init; }

    public float MipLodBias { get; init; }

    public bool AnisotropyEnabled { get; init; }

    public float MaxAnisotropy { get; init; } = 1;

    public bool CompareEnabled { get; init; }

    public CompareFunction CompareFunction { get; init; } = CompareFunction.Always;

    public float MinLod { get; init; }

    public float MaxLod { get; init; } = 32;

    public SamplerBorderColor BorderColor { get; init; }

    public bool UnnormalizedCoordinates { get; init; }
}
