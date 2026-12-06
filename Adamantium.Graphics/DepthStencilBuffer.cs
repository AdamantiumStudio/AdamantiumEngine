using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

public class DepthStencilBuffer : Texture, IDepthStencilBuffer
{
    internal DepthStencilBuffer(IGraphicsDevice device, TextureDescription description, string name = "") : base(device,
        description, name)
    {
    }

    public static DepthStencilBuffer New(IGraphicsDevice graphicsDevice, 
        uint width, 
        uint height, 
        DepthFormat format, 
        MSAALevel msaa,
        ImageAspectFlagBits imageAspect = ImageAspectFlagBits.DepthBit,
        string name = "")
    {
        if (imageAspect.HasFlag(ImageAspectFlagBits.DepthBit))
        {
            imageAspect |= ImageAspectFlagBits.StencilBit;
        }

        TextureDescription description = new TextureDescription
        {
            Width = width,
            Height = height,
            Depth = 1,
            Dimension = TextureDimension.Texture2D,
            ArrayLayers = 1,
            // Copied from, one sample, for a drawing to read the depth drawn before it (CopyDepthBuffer).
            Usage = ImageUsageFlagBits.DepthStencilAttachmentBit | ImageUsageFlagBits.TransferSrcBit,
            Format = (Format)format,
            DesiredImageLayout = ImageLayout.DepthStencilAttachmentOptimal,
            ImageTiling = ImageTiling.Optimal,
            ImageType = ImageType._2d,
            MipLevels = 1,
            SharingMode = SharingMode.Exclusive,
            ImageAspect = imageAspect,
            Samples = msaa
        };

        return new DepthStencilBuffer(graphicsDevice, description, name);
    }

}