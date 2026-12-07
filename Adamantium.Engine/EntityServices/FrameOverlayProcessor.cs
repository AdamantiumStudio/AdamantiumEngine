using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using Serilog;
using Texture = Adamantium.Graphics.Texture;

namespace Adamantium.Engine.EntityServices;

/// <summary>
/// What the world's services draw over the frame a <see cref="ForwardPlusRenderingProcessor"/> has drawn
/// (<see cref="IOverFrameDrawing"/>), as the screen shows it - after the tone mapping, before an editor's tools: a copy of
/// the frame taken, and each drawn over it reading the copy, only while one of them draws - nothing copied otherwise. The
/// scene's processor attaches it beside itself.
/// </summary>
public sealed class FrameOverlayProcessor : RenderingProcessor
{
    private readonly ForwardPlusRenderingProcessor scene;
    // The world's drawings over this frame, gathered each frame.
    private readonly List<IOverFrameDrawing> drawings = [];
    // The frame as it was before what draws over it: the size and format of the output's; null until something first
    // draws over a frame.
    private Texture frameCopy;
    // The device the drawings were drawn on, told when it is done with.
    private IGraphicsDevice drawnOn;

    internal FrameOverlayProcessor(ForwardPlusRenderingProcessor scene)
    {
        this.scene = scene;
    }

    /// <summary>After the scene, before the tools an editor draws over it.</summary>
    public override int Order => 50;

    /// <summary>Each of the world's drawings over the frame that draws now, over a copy of the frame as the screen shows
    /// it; nothing for a scene not drawn this frame. One that fails is said in the log, and the frame stays as the rest
    /// leave it.</summary>
    public override void Draw(AppTime appTime)
    {
        if (scene.FrameCamera is not { } camera || EntityWorld == null)
        {
            return;
        }

        drawings.Clear();
        foreach (var drawing in EntityWorld.GetServices<IOverFrameDrawing>())
        {
            try
            {
                if (drawing.DrawsOver(camera))
                {
                    drawings.Add(drawing);
                }
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "{Drawing} failed to say whether it draws over the frame", drawing.GetType().Name);
            }
        }

        if (drawings.Count == 0)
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

        drawnOn = device;
        foreach (var drawing in drawings)
        {
            try
            {
                drawing.DrawOverFrame(device, camera, frameCopy);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "{Drawing} failed to draw over the frame", drawing.GetType().Name);
            }
        }

        drawings.Clear();
    }

    // The scene's processor hands the frame on; drawn over it, nothing is copied out here.
    public override void EndDraw()
    {
    }

    // Another device: what was held on the one before let go.
    protected override void CreateDeviceResources()
    {
        ReleaseDrawings();
        base.CreateDeviceResources();
    }

    // The window closed.
    public override void UnloadContent()
    {
        ReleaseDrawings();
        base.UnloadContent();
    }

    protected override void OnDetached()
    {
        ReleaseDrawings();
        base.OnDetached();
    }

    // The frame drawn so far into the copy, the frame's rendering going on after with what it drew kept.
    private void CopyFrame(IGraphicsDevice device)
    {
        var target = device.CurrentRenderTarget;
        EnsureFrameCopy(target);
        device.SuspendRendering();
        try
        {
            // A target of many samples is read through what it is resolved into, as its rendering ended.
            device.CopyIntoLayer(target.ResolveTexture ?? target, frameCopy, 0);
        }
        finally
        {
            device.PreserveDepthBetweenPasses();
            device.ResumeRendering();
        }
    }

    // The copy the size and format of target: made anew when that changes, the old one let go once the frames in flight
    // are done with it.
    private void EnsureFrameCopy(ITexture target)
    {
        if (frameCopy is { IsDisposed: false } && frameCopy.Width == target.Width && frameCopy.Height == target.Height
            && frameCopy.SurfaceFormat == target.SurfaceFormat)
        {
            return;
        }

        ReleaseFrameCopy();
        frameCopy = Texture.New(GraphicsDevice, new TextureDescription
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
    private void ReleaseFrameCopy()
    {
        if (frameCopy is { IsDisposed: false })
        {
            frameCopy.GraphicsDevice.AddToDeferDisposeQueue(frameCopy);
        }

        frameCopy = null;
    }

    // The copy let go, and the world's drawings told the device they were drawn on is done with; one that fails is said
    // in the log and the rest still let go.
    private void ReleaseDrawings()
    {
        ReleaseFrameCopy();
        if (drawnOn is not { } device)
        {
            return;
        }

        drawnOn = null;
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
