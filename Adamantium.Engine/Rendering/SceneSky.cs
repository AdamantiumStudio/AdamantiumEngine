using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>A scene's sky as a view draws it: behind everything, and as the light its PBR surfaces take - from the cubes
/// the scene's every view shares (<see cref="SkyEnvironment"/>), which this view makes when it is the first to need them.
/// </summary>
internal sealed class SceneSky : IDisposable
{
    private readonly IGraphicsDevice device;
    private readonly SkyEffect effect;
    private SkyEnvironment environment;
    private SkyCubes cubes;

    public SceneSky(IGraphicsDevice device)
    {
        this.device = device;
        effect = new SkyEffect(device);
    }

    /// <summary>Whether the cubes of <paramref name="sky"/> are made: a sky to draw and to light by.</summary>
    public bool Shows(SkyKind sky) => sky != SkyKind.None && cubes is { IsMade: true } && cubes.Sky == sky;

    /// <summary>Takes the scene's cubes of <paramref name="sky"/> for the frame being recorded, before its pass: made in
    /// it when this view is the first to need them, else waited for. None without a scene.</summary>
    public void Prepare(Scene scene, SkyKind sky)
    {
        var shown = scene == null ? null : SkyEnvironment.Of(scene);
        if (!ReferenceEquals(shown, environment))
        {
            environment?.Leave();
            environment = shown;
            environment?.Join();
        }

        cubes = environment?.TakeCubes(device, effect, sky);
    }

    /// <summary>Tells a PBR effect the environment it is lit by: the sky's cubes once made, else none - its ambient
    /// light from every side alike. The scene's cubes are handed over made or not, as every resource a shader names is
    /// bound; there are none only where there is no scene to draw - none taken, removed, or its universe stopped.
    /// </summary>
    public void SetParameters(Effect target, SkyKind sky, float strength, Camera camera)
    {
        var parameters = target.Parameters;
        parameters["Sky"].SetValue(Shows(sky) ? (uint)sky : 0u);
        parameters["SkyStrength"].SetValue(strength);
        parameters["WorldFromView"].SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        if (cubes == null)
        {
            return;
        }

        parameters["SkyIrradiance"].SetResource(cubes.Irradiance);
        parameters["SkyReflection"].SetResource(cubes.Reflection);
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
        device.DrawOverTarget(effect.SkyBackgroundPass, ColorBlendEquations.Opaque);
    }

    /// <summary>Leaves the scene's sky - the last view to leave lets go of its cubes - and lets go of the effect.</summary>
    public void Dispose()
    {
        environment?.Leave();
        environment = null;
        cubes = null;
        effect.Dispose();
    }
}
