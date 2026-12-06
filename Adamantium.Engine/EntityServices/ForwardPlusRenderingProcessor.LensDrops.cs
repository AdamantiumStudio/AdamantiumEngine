using System;
using System.Runtime.CompilerServices;
using Adamantium.Core;
using Adamantium.ECS.Components;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Texture = Adamantium.Graphics.Texture;

namespace Adamantium.Engine.EntityServices;

// Water drops on the lens of the camera the scene is seen through (Camera.WetLens), over the frame drawn: a copy of
// the frame taken, and the drops drawn over it bending the copy - only while they are there, a few seconds a wetting.
public partial class ForwardPlusRenderingProcessor
{
    /// <summary>The seconds drops on the lens take to run down and dry.</summary>
    public const float LensDropsDrySeconds = 5f;

    // How far a drop bends what is behind it, in its radii.
    private const float LensDropsBending = 1.6f;

    private LensDropsEffect lensDropsEffect;
    // The frame as it was before the drops: the size and format of the output's; null until a wet lens first wants it.
    private Texture lensDropsFrame;
    // Each camera looked through: its wettings already seen and when the last began - kept while the camera is, so one
    // looked through again shows the drops still on it, no more.
    private readonly ConditionalWeakTable<Camera, LensWetting> lensWettings = new();
    // The seconds the processor has drawn for.
    private double lensSeconds;

    // The drops on the lens of the camera seen through, over the frame drawn; nothing while it is dry or capturing.
    private void DrawLensDrops(AppTime time)
    {
        lensSeconds += time.FrameTime;
        if (ActiveCamera is not { } camera || capturing || !prepared)
        {
            return;
        }

        // A camera first looked through takes the wettings it had before - in a script's start, say - as new.
        var lens = lensWettings.GetOrCreateValue(camera);
        if (camera.LensWettings != lens.Seen)
        {
            lens.Seen = camera.LensWettings;
            lens.WetAt = lensSeconds;
            // Each wetting's water its own, in every run of the game.
            lens.Seed = Random.Shared.Next(4096);
        }

        var age = lensSeconds - lens.WetAt;
        if (age >= LensDropsDrySeconds)
        {
            return;
        }

        var device = GraphicsDevice;
        var target = device.CurrentRenderTarget;
        EnsureLensDropsFrame(target);
        device.SuspendRendering();
        try
        {
            // A target of many samples is read through what it is resolved into, as its rendering ended.
            device.CopyIntoLayer(target.ResolveTexture ?? target, lensDropsFrame, 0);
        }
        finally
        {
            device.PreserveDepthBetweenPasses();
            device.ResumeRendering();
        }

        lensDropsEffect.EdgeSampler.SetResource(SamplerStates.LinearClampToEdge);
        lensDropsEffect.Frame.SetValue(device.MainDevice.DescriptorManager.TextureIndex(lensDropsFrame));
        lensDropsEffect.Lens.SetValue(new Vector4F(1f / target.Width, 1f / target.Height,
            (float)target.Width / target.Height, (float)age));
        lensDropsEffect.Drops.SetValue(new Vector4F(lens.Seed,LensDropsDrySeconds, LensDropsBending, 0));
        DrawOverTarget(lensDropsEffect.LensDropsDropsPass, ColorBlendEquations.Premultiplied);
    }

    // The copy the size and format of target: made anew when that changes, the old one let go once the frames in flight
    // are done with it.
    private void EnsureLensDropsFrame(ITexture target)
    {
        if (lensDropsFrame is { IsDisposed: false } && lensDropsFrame.Width == target.Width
            && lensDropsFrame.Height == target.Height && lensDropsFrame.SurfaceFormat == target.SurfaceFormat)
        {
            return;
        }

        ReleaseLensDropsFrame();
        lensDropsFrame = Texture.New(GraphicsDevice, new TextureDescription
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
        }, "Lens drops' frame");
    }

    // Let go through the device that made it: when the output moves to another device, GraphicsDevice is already the
    // new one by the time the old device's resources are released.
    private void ReleaseLensDropsFrame()
    {
        if (lensDropsFrame is { IsDisposed: false })
        {
            lensDropsFrame.GraphicsDevice.AddToDeferDisposeQueue(lensDropsFrame);
        }

        lensDropsFrame = null;
    }
}
