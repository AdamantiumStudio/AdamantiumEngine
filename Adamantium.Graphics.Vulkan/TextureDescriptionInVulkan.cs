using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>What a <see cref="TextureDescription"/> is in Vulkan's terms: the image type, the create flags, the create info.</summary>
internal static class TextureDescriptionInVulkan
{
    /// <summary>The Vulkan image type of a texture of <paramref name="description"/>'s dimension.</summary>
    public static ImageType VulkanImageType(this TextureDescription description) => description.Dimension switch
    {
        TextureDimension.Texture1D => ImageType._1d,
        TextureDimension.Texture2D or TextureDimension.TextureCube => ImageType._2d,
        TextureDimension.Texture3D => ImageType._3d,
        _ => throw new ArgumentOutOfRangeException(nameof(description), $"A texture of {description.Dimension} dimension")
    };

    /// <summary>The Vulkan create flags of a texture of <paramref name="description"/>: a cube's are cube compatible.</summary>
    public static ImageCreateFlagBits CreateFlags(this TextureDescription description) =>
        description.Dimension == TextureDimension.TextureCube ? ImageCreateFlagBits.CubeCompatibleBit : 0;

    /// <summary>The <see cref="ImageCreateInfo"/> a texture of <paramref name="description"/> is made with.</summary>
    public static ImageCreateInfo ToImageCreateInfo(this TextureDescription description)
    {
        return new ImageCreateInfo()
        {
            ImageType = description.VulkanImageType(),
            Extent = new Extent3D() { Width = description.Width, Height = description.Height, Depth = description.Depth },
            MipLevels = description.MipLevels,
            ArrayLayers = description.ArrayLayers,
            Format = description.Format.VulkanFormat(),
            Samples = (SampleCountFlagBits)description.Samples,
            Usage = (ImageUsageFlagBits)description.Usage,
            SharingMode = (SharingMode)description.SharingMode,
            Tiling = (ImageTiling)description.ImageTiling,
            InitialLayout = (ImageLayout)description.InitialLayout,
            Flags = description.CreateFlags(),
        };
    }
}
