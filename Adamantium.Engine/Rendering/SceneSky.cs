using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using GraphicsDevice = Adamantium.Graphics.GraphicsDevice;

namespace Adamantium.Engine.Rendering;

/// <summary>A scene's sky as a view draws it: behind everything, and made - once for a kind of sky - into the pictures the
/// PBR surfaces take their light from: the light round each normal, and the sky mirrored at each roughness.</summary>
internal sealed class SceneSky
{
    // The light round a normal small, the mirrored sky from this wide, each rougher one half the one before.
    private const uint IrradianceWidth = 64;
    private const uint ReflectionWidth = 256;
    private const int ReflectionLevels = 6;

    private readonly IGraphicsDevice device;
    private readonly SkyEffect effect;
    private readonly IRenderTarget[] pictureTargets = new IRenderTarget[1];
    private readonly IRenderTarget[] frameTargets = new IRenderTarget[1];
    private readonly uint[] reflectionIndices = new uint[ReflectionLevels];
    private IRenderTarget irradiance;
    private IRenderTarget[] reflections = [];
    private SkyKind? made;

    public SceneSky(IGraphicsDevice device)
    {
        this.device = device;
        effect = new SkyEffect(device);
    }

    /// <summary>Whether the pictures of <paramref name="sky"/> are made: a sky to draw and to light by.</summary>
    public bool Shows(SkyKind sky) => sky != SkyKind.None && made == sky;

    /// <summary>Makes the pictures of <paramref name="sky"/>, unless they are made already; before the frame's pass, the
    /// device's targets as they were after.</summary>
    public void Make(SkyKind sky)
    {
        if (sky == SkyKind.None || made == sky)
        {
            return;
        }

        var targets = device.CurrentRenderTarget;
        var depth = device.CurrentDepthStencilBuffer;
        var samples = device.MSAALevel;
        EnsurePictures();
        effect.Sky.SetValue((uint)sky);
        device.SetDepthBuffer(null);
        device.MSAALevel = MSAALevel.None;
        try
        {
            effect.SkyStep.SetValue(new Vector2F(1f / irradiance.Width, 1f / irradiance.Height));
            FrameDrawing.DrawPicture(device, effect.SkyIrradiancePass, irradiance, ColorBlendEquations.Opaque, false,
                pictureTargets);
            for (var level = 0; level < ReflectionLevels; level++)
            {
                var picture = reflections[level];
                effect.SkyStep.SetValue(new Vector2F(1f / picture.Width, 1f / picture.Height));
                effect.SkyRoughness.SetValue(level / (float)(ReflectionLevels - 1));
                FrameDrawing.DrawPicture(device, effect.SkyReflectionPass, picture, ColorBlendEquations.Opaque, false,
                    pictureTargets);
            }

            made = sky;
        }
        finally
        {
            device.SetDepthBuffer(depth);
            device.MSAALevel = samples;
            frameTargets[0] = targets;
            device.SetRenderTargets(frameTargets);
        }
    }

    /// <summary>Tells a PBR effect the environment it is lit by: the sky's pictures once made, else none - its ambient
    /// light from every side alike.</summary>
    public void SetParameters(Effect target, SkyKind sky, float strength, Camera camera)
    {
        var parameters = target.Parameters;
        var shows = Shows(sky);
        parameters["Sky"].SetValue(shows ? (uint)sky : 0u);
        parameters["SkyStrength"].SetValue(strength);
        if (!shows)
        {
            return;
        }

        var descriptors = ((GraphicsDevice)device).DescriptorManager;
        parameters["WorldFromView"].SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        parameters["SkyIrradiance"].SetValue(descriptors.TextureIndex(irradiance));
        for (var level = 0; level < ReflectionLevels; level++)
        {
            reflectionIndices[level] = descriptors.TextureIndex(reflections[level]);
        }

        parameters["SkyReflections"].SetValue(reflectionIndices);
    }

    /// <summary>The sky over the whole of the frame drawn into, before anything else: its light into a linear frame, as
    /// the screen shows it into any other. Nothing until its pictures are made.</summary>
    public void DrawBackground(SkyKind sky, float strength, Camera camera, bool linearFrame)
    {
        if (!Shows(sky))
        {
            return;
        }

        var projection = camera.ProjectionMatrix;
        effect.LinearFrame.SetValue(linearFrame ? 1u : 0u);
        effect.Sky.SetValue((uint)sky);
        effect.SkyStrength.SetValue(strength);
        effect.WorldFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        effect.InverseScale.SetValue(new Vector2F(1f / projection.M11, 1f / projection.M22));
        effect.FlatView.SetValue(projection.M44 > 0f ? 1u : 0u);
        FrameDrawing.DrawOverTarget(device, effect.SkyBackgroundPass, ColorBlendEquations.Opaque);
    }

    /// <summary>Lets go of the pictures, once the frames in flight are done with them, and of the effect.</summary>
    public void Release()
    {
        ReleasePictures();
        effect.Dispose();
    }

    private void EnsurePictures()
    {
        if (irradiance is { IsDisposed: false })
        {
            return;
        }

        ReleasePictures();
        irradiance = device.CreateRenderTarget(IrradianceWidth, IrradianceWidth / 2, MSAALevel.None,
            Format.R16G16B16A16_SFLOAT, ImageUsageFlagBits.SampledBit, ImageLayout.ColorAttachmentOptimal, "Sky light");
        reflections = new IRenderTarget[ReflectionLevels];
        for (var level = 0; level < ReflectionLevels; level++)
        {
            var width = ReflectionWidth >> level;
            reflections[level] = device.CreateRenderTarget(width, width / 2, MSAALevel.None,
                Format.R16G16B16A16_SFLOAT, ImageUsageFlagBits.SampledBit, ImageLayout.ColorAttachmentOptimal,
                $"Sky mirrored {level}");
        }
    }

    private void ReleasePictures()
    {
        foreach (var picture in (IRenderTarget[])[irradiance, .. reflections])
        {
            if (picture is IDisposable disposable && !picture.IsDisposed)
                picture.GraphicsDevice.AddToDeferDisposeQueue(disposable);
        }

        irradiance = null;
        reflections = [];
        made = null;
    }
}
