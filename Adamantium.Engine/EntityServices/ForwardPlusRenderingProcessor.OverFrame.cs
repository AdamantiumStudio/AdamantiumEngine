using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using Serilog;
using Texture = Adamantium.Graphics.Texture;

namespace Adamantium.Engine.EntityServices;

// What the world's services draw over the frame drawn (IOverFrameDrawing): a copy of the frame taken, and each drawn
// over it reading the copy - only while one of them draws, nothing copied otherwise.
public partial class ForwardPlusRenderingProcessor
{
    // The world's drawings over this frame, gathered each frame.
    private readonly List<IOverFrameDrawing> overFrameDrawings = [];
    // The frame as it was before what draws over it: the size and format of the output's; null until something first
    // draws over a frame.
    private Texture overFrameCopy;
    // The device the drawings over frames were drawn on, told when it is done with.
    private IGraphicsDevice overFrameDrawnOn;

    // Each of the world's drawings over the frame that draws now, over a copy of the frame as the screen shows it;
    // nothing while capturing. One that fails is said in the log, and the frame stays as the rest leave it.
    private void DrawOverFrame()
    {
        if (ActiveCamera is not { } camera || capturing || !prepared || EntityWorld == null)
        {
            return;
        }

        overFrameDrawings.Clear();
        foreach (var drawing in EntityWorld.GetServices<IOverFrameDrawing>())
        {
            try
            {
                if (drawing.DrawsOver(camera))
                {
                    overFrameDrawings.Add(drawing);
                }
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "{Drawing} failed to say whether it draws over the frame",
                    drawing.GetType().Name);
            }
        }

        if (overFrameDrawings.Count == 0)
        {
            return;
        }

        var device = GraphicsDevice;
        try
        {
            CopyFrame(device);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Copying the frame to draw over it failed");
            return;
        }

        overFrameDrawnOn = device;
        foreach (var drawing in overFrameDrawings)
        {
            try
            {
                drawing.DrawOverFrame(device, camera, overFrameCopy);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "{Drawing} failed to draw over the frame", drawing.GetType().Name);
            }
        }

        overFrameDrawings.Clear();
    }

    // The frame drawn so far into the copy, the frame's rendering going on after with what it drew kept.
    private void CopyFrame(IGraphicsDevice device)
    {
        var target = device.CurrentRenderTarget;
        EnsureOverFrameCopy(target);
        device.SuspendRendering();
        try
        {
            // A target of many samples is read through what it is resolved into, as its rendering ended.
            device.CopyIntoLayer(target.ResolveTexture ?? target, overFrameCopy, 0);
        }
        finally
        {
            device.PreserveDepthBetweenPasses();
            device.ResumeRendering();
        }
    }

    // The copy the size and format of target: made anew when that changes, the old one let go once the frames in flight
    // are done with it.
    private void EnsureOverFrameCopy(ITexture target)
    {
        if (overFrameCopy is { IsDisposed: false } && overFrameCopy.Width == target.Width
            && overFrameCopy.Height == target.Height && overFrameCopy.SurfaceFormat == target.SurfaceFormat)
        {
            return;
        }

        ReleaseOverFrameCopy();
        overFrameCopy = Texture.New(GraphicsDevice, new TextureDescription
        {
            Width = target.Width,
            Height = target.Height,
            Depth = 1,
            ArrayLayers = 1,
            MipLevels = 1,
            Samples = MSAALevel.None,
            Format = target.SurfaceFormat,
            InitialLayout = ImageLayout.Undefined,
            DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal,
            ImageType = ImageType._2d,
            ImageAspect = ImageAspectFlagBits.ColorBit,
            ImageTiling = ImageTiling.Optimal,
            Usage = ImageUsageFlagBits.SampledBit | ImageUsageFlagBits.TransferDstBit,
            Dimension = TextureDimension.Texture2D
        }, "Frame drawn over");
    }

    // Let go through the device that made it: when the output moves to another device, GraphicsDevice is already the
    // new one by the time the old device's resources are released.
    private void ReleaseOverFrameCopy()
    {
        if (overFrameCopy is { IsDisposed: false })
        {
            overFrameCopy.GraphicsDevice.AddToDeferDisposeQueue(overFrameCopy);
        }

        overFrameCopy = null;
    }

    // The copy let go, and the world's drawings over frames told the device they were drawn on is done with; one that
    // fails is said in the log and the rest still let go.
    private void ReleaseOverFrameDrawings()
    {
        ReleaseOverFrameCopy();
        if (overFrameDrawnOn is not { } device)
        {
            return;
        }

        overFrameDrawnOn = null;
        if (EntityWorld == null)
        {
            return;
        }

        foreach (var drawing in EntityWorld.GetServices<IOverFrameDrawing>())
        {
            try
            {
                drawing.ReleaseDevice(device);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "{Drawing} failed to let go of a device", drawing.GetType().Name);
            }
        }
    }
}
