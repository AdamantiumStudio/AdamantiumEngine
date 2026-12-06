using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

public class DepthStencilBuffer : Texture, IDepthStencilBuffer
{
    // The depth alone as a shader reads it: made once asked for, disposed with the buffer.
    private DepthView depthView;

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

    /// <summary>A buffer of one sample whose depth shaders read (<see cref="DepthTexture"/>): another buffer's depth
    /// resolved or copied into it by <see cref="IGraphicsDevice.CopyDepthBuffer"/>.</summary>
    public static DepthStencilBuffer NewReadable(IGraphicsDevice graphicsDevice, uint width, uint height,
        SurfaceFormat format, string name = "")
    {
        var description = new TextureDescription
        {
            Width = width,
            Height = height,
            Depth = 1,
            Dimension = TextureDimension.Texture2D,
            ArrayLayers = 1,
            // Resolved into as an attachment, copied into, read by shaders.
            Usage = ImageUsageFlagBits.DepthStencilAttachmentBit | ImageUsageFlagBits.TransferDstBit
                    | ImageUsageFlagBits.SampledBit,
            Format = format,
            InitialLayout = ImageLayout.Undefined,
            DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal,
            ImageTiling = ImageTiling.Optimal,
            ImageType = ImageType._2d,
            MipLevels = 1,
            SharingMode = SharingMode.Exclusive,
            ImageAspect = format.HasStencilFormat()
                ? ImageAspectFlagBits.DepthBit | ImageAspectFlagBits.StencilBit
                : ImageAspectFlagBits.DepthBit,
            Samples = MSAALevel.None
        };

        return new DepthStencilBuffer(graphicsDevice, description, name);
    }

    public ITexture DepthTexture
    {
        get
        {
            if (IsDisposed || (Description.Usage & ImageUsageFlagBits.SampledBit) == 0)
            {
                return null;
            }

            if (depthView is not { IsDisposed: false })
            {
                depthView = new DepthView(this);
            }

            return depthView;
        }
    }

    protected override void Dispose(bool disposeManaged)
    {
        depthView?.Dispose();
        depthView = null;
        base.Dispose(disposeManaged);
    }
}
