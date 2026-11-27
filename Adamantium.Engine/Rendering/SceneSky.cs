using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>A scene's sky as a view draws it: behind everything, and made - once for a kind of sky - into the cubes the
/// PBR surfaces take their light from: the light round each normal, and the sky mirrored at each roughness, a rougher
/// one at each smaller level.</summary>
internal sealed class SceneSky
{
    // The light round a normal changes slowly and is small; the mirrored sky is sharp at its first level.
    private const uint IrradianceWidth = 32;
    private const uint ReflectionWidth = 128;
    private const uint ReflectionLevels = 6;
    private const uint Faces = 6;

    private readonly IGraphicsDevice device;
    private readonly SkyEffect effect;
    private readonly IRenderTarget[] pictureTargets = new IRenderTarget[1];
    private readonly IRenderTarget[] frameTargets = new IRenderTarget[1];
    private ITexture irradiance;
    private ITexture reflection;
    private SkyKind? made;

    public SceneSky(IGraphicsDevice device)
    {
        this.device = device;
        effect = new SkyEffect(device);
    }

    /// <summary>Whether the cubes of <paramref name="sky"/> are made: a sky to draw and to light by.</summary>
    public bool Shows(SkyKind sky) => sky != SkyKind.None && made == sky;

    /// <summary>Makes the cubes of <paramref name="sky"/>, unless they are made already; before the frame's pass, the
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
        EnsureCubes();
        effect.Sky.SetValue((uint)sky);
        device.SetDepthBuffer(null);
        device.MSAALevel = MSAALevel.None;
        try
        {
            for (var face = 0u; face < Faces; face++)
            {
                effect.SkyFace.SetValue(face);
                DrawFace(effect.SkyIrradiancePass, irradiance.GetPartTarget(face, 0));
                for (var level = 0u; level < ReflectionLevels; level++)
                {
                    effect.SkyRoughness.SetValue(level / (float)(ReflectionLevels - 1));
                    DrawFace(effect.SkyReflectionPass, reflection.GetPartTarget(face, level));
                }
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

    /// <summary>Tells a PBR effect the environment it is lit by: the sky's cubes once made, else none - its ambient
    /// light from every side alike. The cubes are handed over either way, as every resource a shader names is bound.
    /// </summary>
    public void SetParameters(Effect target, SkyKind sky, float strength, Camera camera)
    {
        EnsureCubes();
        var parameters = target.Parameters;
        parameters["Sky"].SetValue(Shows(sky) ? (uint)sky : 0u);
        parameters["SkyStrength"].SetValue(strength);
        parameters["WorldFromView"].SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        parameters["SkyIrradiance"].SetResource(irradiance);
        parameters["SkyReflection"].SetResource(reflection);
        parameters["skySampler"].SetResource(SamplerStates.LinearClampToEdge);
    }

    /// <summary>The sky over the whole of the frame drawn into, before anything else: its light into a linear frame, as
    /// the screen shows it into any other. Nothing until its cubes are made.</summary>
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

    /// <summary>Lets go of the cubes, once the frames in flight are done with them, and of the effect.</summary>
    public void Release()
    {
        ReleaseCubes();
        effect.Dispose();
    }

    private void DrawFace(IEffectPass pass, IRenderTarget face)
    {
        effect.SkyStep.SetValue(1f / face.Width);
        FrameDrawing.DrawPicture(device, pass, face, ColorBlendEquations.Opaque, false, pictureTargets);
    }

    private void EnsureCubes()
    {
        if (irradiance is { IsDisposed: false } && reflection is { IsDisposed: false })
        {
            return;
        }

        ReleaseCubes();
        irradiance = device.CreateCubeTarget(IrradianceWidth, 1, Format.R16G16B16A16_SFLOAT, "Sky light");
        reflection = device.CreateCubeTarget(ReflectionWidth, ReflectionLevels, Format.R16G16B16A16_SFLOAT,
            "Sky mirrored");
    }

    private void ReleaseCubes()
    {
        ReleaseCube(irradiance);
        ReleaseCube(reflection);
        irradiance = null;
        reflection = null;
        made = null;
    }

    private static void ReleaseCube(ITexture cube)
    {
        if (cube is IDisposable disposable && !cube.IsDisposed)
        {
            cube.GraphicsDevice.AddToDeferDisposeQueue(disposable);
        }
    }
}
