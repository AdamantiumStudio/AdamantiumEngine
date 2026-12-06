using System;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Serilog;

namespace Adamantium.Engine.EntityServices;

// The depth the scene's opaque surfaces leave, copied for what is drawn into its light to read: water fading where it
// meets what stands in it.
public partial class ForwardPlusRenderingProcessor
{
    // The copy, one sample, of the depth buffer's format and size; null until a drawing first wants it.
    private DepthStencilBuffer sceneDepth;
    // The depth format the device was found to make no copy of to read: not asked again.
    private SurfaceFormat? depthFormatRefused;
    // Whether the copy is readied for the frame, and whether the frame's depth is resolved into it as the rendering the
    // scene's surfaces are drawn in ends: the copy is taken this frame.
    private bool sceneDepthReady;
    private bool sceneDepthResolving;

    // Before the frame's rendering begins: the copy made ready, resolved into from the rendering the scene's surfaces
    // are drawn in - the frame's own, begun next, or the scene's light, resolved from as it is entered.
    private void ReadySceneDepth()
    {
        sceneDepthReady = false;
        sceneDepthResolving = false;
        if (GraphicsDevice.CurrentDepthStencilBuffer is not { } depth || !EnsureSceneDepth(depth))
        {
            return;
        }

        sceneDepthReady = true;
        if (!highDynamicRange)
        {
            ResolveSceneDepth();
        }
    }

    // The depth buffer, of many samples, resolved into the copy as each rendering into it from now on ends - all a depth
    // of many samples comes to one by: before the rendering the scene's surfaces are drawn in begins.
    private void ResolveSceneDepth()
    {
        GraphicsDevice.ResolveDepthInto(sceneDepth);
        sceneDepthResolving = true;
    }

    // The depth drawn so far, copied, as a texture a shader reads; null while capturing, without the copy readied in
    // PreRender, or where the device reads none of its format.
    private ITexture CopySceneDepth()
    {
        if (capturing || !sceneDepthResolving)
        {
            return null;
        }

        sceneDepthResolving = false;
        var device = GraphicsDevice;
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

        return sceneDepth.DepthTexture;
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
            sceneDepth = DepthStencilBuffer.NewReadable(GraphicsDevice, depth.Width, depth.Height, depth.SurfaceFormat,
                "Scene's depth");
            return true;
        }
        catch (NotSupportedException exception)
        {
            depthFormatRefused = depth.SurfaceFormat;
            Log.Logger.Warning(exception, "The scene's depth is not read by what is drawn into its light");
            return false;
        }
    }

    // Let go through the device that made it: when the output moves to another device, GraphicsDevice is already the
    // new one by the time the old device's resources are released.
    private void ReleaseSceneDepth()
    {
        if (sceneDepth is { IsDisposed: false })
        {
            sceneDepth.GraphicsDevice.AddToDeferDisposeQueue(sceneDepth);
        }

        sceneDepth = null;
        sceneDepthReady = false;
        sceneDepthResolving = false;
    }
}
