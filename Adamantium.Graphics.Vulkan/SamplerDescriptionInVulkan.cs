using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>What a <see cref="SamplerDescription"/> is in Vulkan's terms.</summary>
internal static class SamplerDescriptionInVulkan
{
    /// <summary>The <see cref="SamplerCreateInfo"/> a sampler of <paramref name="description"/> is made with.</summary>
    public static SamplerCreateInfo ToSamplerCreateInfo(this SamplerDescription description) => new()
    {
        MagFilter = (Filter)description.MagFilter,
        MinFilter = (Filter)description.MinFilter,
        MipmapMode = (SamplerMipmapMode)description.MipmapFilter,
        AddressModeU = (SamplerAddressMode)description.AddressModeU,
        AddressModeV = (SamplerAddressMode)description.AddressModeV,
        AddressModeW = (SamplerAddressMode)description.AddressModeW,
        MipLodBias = description.MipLodBias,
        AnisotropyEnable = description.AnisotropyEnabled,
        MaxAnisotropy = description.MaxAnisotropy,
        CompareEnable = description.CompareEnabled,
        CompareOp = (CompareOp)description.CompareFunction,
        MinLod = description.MinLod,
        MaxLod = description.MaxLod,
        BorderColor = (BorderColor)description.BorderColor,
        UnnormalizedCoordinates = description.UnnormalizedCoordinates
    };
}
