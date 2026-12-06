using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using Serilog;
using Texture = Adamantium.Graphics.Texture;

namespace Adamantium.Engine.EntityServices;

// The depth the scene's opaque surfaces leave, copied for what is drawn into its light to read: water fading where it
// meets what stands in it.
public partial class ForwardPlusRenderingProcessor
{
    // The copy, one sample, of the depth buffer's format and size; null until a drawing first wants it.
    private Texture sceneDepth;
    // The depth format the device was found to make no copy of to read: not asked again.
    private SurfaceFormat? depthFormatRefused;

    // The depth drawn so far, copied, as a texture a shader reads; null while capturing, without a depth buffer, or where
    // the device reads none of its format.
    private ITexture CopySceneDepth()
    {
        var device = GraphicsDevice;
        if (capturing || device.CurrentDepthStencilBuffer is not { } depth || !EnsureSceneDepth(depth))
        {
            return null;
        }

        device.SuspendRendering();
        try
        {
            device.CopyDepthBuffer(sceneDepth);
        }
        finally
        {
            device.PreserveDepthBetweenPasses();
            device.ResumeRendering();
        }

        return sceneDepth.GetDepthTexture();
    }

    // The copy the size and format of depth: made anew when it changes, the old one let go once the frames in flight are
    // done with it. False where the device makes none of its format to read.
    private bool EnsureSceneDepth(ITexture depth)
    {
        if (sceneDepth is { IsDisposed: false } && sceneDepth.Width == depth.Width && sceneDepth.Height == depth.Height
            && sceneDepth.SurfaceFormat == depth.SurfaceFormat)
        {
            return true;
        }

        if (depthFormatRefused == depth.SurfaceFormat)
        {
            return false;
        }

        ReleaseSceneDepth();
        try
        {
            sceneDepth = Texture.New(GraphicsDevice, new TextureDescription
            {
                Width = depth.Width,
                Height = depth.Height,
                Depth = 1,
                ArrayLayers = 1,
                MipLevels = 1,
                Samples = MSAALevel.None,
                Format = depth.SurfaceFormat,
                InitialLayout = ImageLayout.Undefined,
                DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal,
                ImageType = ImageType._2d,
                ImageAspect = depth.ImageAspect,
                ImageTiling = ImageTiling.Optimal,
                Usage = ImageUsageFlagBits.DepthStencilAttachmentBit | ImageUsageFlagBits.SampledBit
                    | ImageUsageFlagBits.TransferDstBit,
                Dimension = TextureDimension.Texture2D
            }, "Scene's depth");
            return true;
        }
        catch (NotSupportedException exception)
        {
            depthFormatRefused = depth.SurfaceFormat;
            Log.Logger.Warning(exception, "The scene's depth is not read by what is drawn into its light");
            return false;
        }
    }

    // By the device that made it, which may no longer be the processor's.
    private void ReleaseSceneDepth()
    {
        if (sceneDepth is { IsDisposed: false })
        {
            sceneDepth.GraphicsDevice.AddToDeferDisposeQueue(sceneDepth);
        }

        sceneDepth = null;
    }
}
