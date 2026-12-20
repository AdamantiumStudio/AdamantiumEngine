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
        TextureAspects imageAspect = TextureAspects.Depth,
        string name = "")
    {
        if (imageAspect.HasFlag(TextureAspects.Depth))
        {
            imageAspect |= TextureAspects.Stencil;
        }

        TextureDescription description = new TextureDescription
        {
            Width = width,
            Height = height,
            Depth = 1,
            Dimension = TextureDimension.Texture2D,
            ArrayLayers = 1,
            // Copied from, one sample, for a drawing to read the depth drawn before it (CopyDepthBuffer).
            Usage = TextureUsage.DepthStencilTarget | TextureUsage.CopySource,
            Format = (Format)format,
            DesiredImageLayout = TextureLayout.DepthStencilTarget,
            ImageTiling = TextureTiling.Optimal,
            MipLevels = 1,
            SharingMode = TextureSharing.Exclusive,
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
            Usage = TextureUsage.DepthStencilTarget | TextureUsage.CopyDestination | TextureUsage.Sampled,
            Format = format,
            InitialLayout = TextureLayout.Undefined,
            DesiredImageLayout = TextureLayout.ShaderRead,
            ImageTiling = TextureTiling.Optimal,
            MipLevels = 1,
            SharingMode = TextureSharing.Exclusive,
            ImageAspect = format.HasStencilFormat()
                ? TextureAspects.Depth | TextureAspects.Stencil
                : TextureAspects.Depth,
            Samples = MSAALevel.None
        };

        return new DepthStencilBuffer(graphicsDevice, description, name);
    }

    public ITexture DepthTexture
    {
        get
        {
            if (IsDisposed || (Description.Usage & TextureUsage.Sampled) == 0)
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
