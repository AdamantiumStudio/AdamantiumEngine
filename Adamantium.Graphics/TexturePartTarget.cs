using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

/// <summary>One layer of another texture's image - a cube's face - at one mip level, a target of its own: a 2D view onto
/// that part alone, whose barriers move that part alone.</summary>
internal sealed class TexturePartTarget : Texture, IRenderTarget
{
    private readonly ImageSubresourceRange range;

    public TexturePartTarget(Texture image, uint layer, uint level)
        : base(image.GraphicsDevice, image.GetImage(), PartDescription(image.Description, level), 0,
            $"{image.Name} {layer}:{level}")
    {
        range = new ImageSubresourceRange
        {
            AspectMask = image.Description.ImageAspect,
            BaseMipLevel = level,
            LevelCount = 1,
            BaseArrayLayer = layer,
            LayerCount = 1
        };
        var info = new ImageViewCreateInfo
        {
            Image = image.GetImage(),
            ViewType = ImageViewType._2d,
            Format = image.Info.Format,
            Components = image.Info.Components,
            SubresourceRange = range
        };
        ImageView = GraphicsDevice.LogicalDevice.CreateImageView(info);
        Info = info;
    }

    public ITexture ResolveTexture => this;

    internal override bool SharesItsImage => true;

    internal override ImageSubresourceRange Part => range;

    private static TextureDescription PartDescription(TextureDescription description, uint level)
    {
        description.Width = Math.Max(1u, description.Width >> (int)level);
        description.Height = Math.Max(1u, description.Height >> (int)level);
        description.MipLevels = 1;
        description.ArrayLayers = 1;
        description.Dimension = TextureDimension.Texture2D;
        description.Flags &= ~ImageCreateFlagBits.CubeCompatibleBit;
        return description;
    }
}
