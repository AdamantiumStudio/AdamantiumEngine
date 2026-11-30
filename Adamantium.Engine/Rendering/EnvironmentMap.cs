using Adamantium.ECS;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>What surrounds a scene, as its PBR surfaces take light from it: a cube of the light round each normal - what
/// the sides away from the sun gather - and a cube of what is mirrored at each roughness, a rougher surface at each
/// smaller level. Made, for now, from one kind of sky. One view makes it in its frame, which signals its timeline once
/// the GPU has; the frame of any other view - each goes to a queue of its own - waits for that before it reads it. Let go
/// of whole, once no frame in flight reads it - or with its device, as its resource.</summary>
internal sealed class EnvironmentMap : GraphicsResource
{
    // The light round a normal changes slowly and is small; the mirrored sky is sharp at its first level.
    private const uint IrradianceWidth = 32;
    private const uint ReflectionWidth = 128;
    private const uint ReflectionLevels = 6;
    private const uint Faces = 6;
    private const ulong Made = 1;

    private readonly IGraphicsDevice home;
    private readonly Semaphore timeline;
    private readonly IRenderTarget[] frameTargets = new IRenderTarget[1];
    private bool isMade;

    /// <summary>An environment map of <paramref name="sky"/> on <paramref name="home"/>, the device the scene's views share
    /// textures on; nothing in it until one view makes it.</summary>
    public EnvironmentMap(IGraphicsDevice home, SkyKind sky) : base(home, "Environment map")
    {
        this.home = home;
        Sky = sky;
        Irradiance = home.CreateCubeTarget(IrradianceWidth, 1, Format.R16G16B16A16_SFLOAT, "Environment light");
        Reflection = home.CreateCubeTarget(ReflectionWidth, ReflectionLevels, Format.R16G16B16A16_SFLOAT,
            "Environment reflections");
        timeline = home.CreateTimelineSemaphore();
    }

    public SkyKind Sky { get; }

    public IGraphicsDevice Home => home;

    /// <summary>The cube of the light round each normal.</summary>
    public ITexture Irradiance { get; }

    /// <summary>The cube of what is mirrored, a rougher surface at each smaller level.</summary>
    public ITexture Reflection { get; }

    /// <summary>Whether a view has made it: it holds the sky once the frame it was made in is done.</summary>
    public bool IsMade => isMade;

    /// <summary>Lets go of it once no frame in flight reads it.</summary>
    public void Retire()
    {
        home.AddToDeferDisposeQueue(this);
    }

    /// <summary>Draws the sky into both cubes in the frame <paramref name="device"/> is recording, before its pass, by
    /// <paramref name="effect"/>, that frame then signalling it is made; the device's targets as they were after.
    /// </summary>
    public void Make(IGraphicsDevice device, SkyEffect effect)
    {
        var targets = device.CurrentRenderTarget;
        var depth = device.CurrentDepthStencilBuffer;
        var samples = device.MSAALevel;
        effect.Sky.SetValue((uint)Sky);
        device.SetDepthBuffer(null);
        device.MSAALevel = MSAALevel.None;
        try
        {
            for (var face = 0u; face < Faces; face++)
            {
                effect.SkyFace.SetValue(face);
                DrawFace(device, effect, effect.SkyIrradiancePass, Irradiance.GetPartTarget(face, 0));
                for (var level = 0u; level < ReflectionLevels; level++)
                {
                    effect.SkyRoughness.SetValue(level / (float)(ReflectionLevels - 1));
                    DrawFace(device, effect, effect.SkyReflectionPass, Reflection.GetPartTarget(face, level));
                }
            }

            device.AddSignalSemaphore(timeline, Made);
            isMade = true;
        }
        finally
        {
            device.SetDepthBuffer(depth);
            device.MSAALevel = samples;
            frameTargets[0] = targets;
            device.SetRenderTargets(frameTargets);
        }
    }

    /// <summary>Has the frame <paramref name="device"/> is recording wait for the map to be made, unless the GPU has made
    /// it already. Not for the frame that makes it, which would wait for itself.</summary>
    public void Await(IGraphicsDevice device)
    {
        if (isMade && device.TimelineValueOf(timeline) < Made)
        {
            device.AddWaitSemaphore(timeline, PipelineStageFlagBits2.FragmentShaderBit, Made);
        }
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Release(Irradiance);
            Release(Reflection);
            home.Destroy(timeline);
        }

        base.Dispose(disposeManagedResources);
    }

    private void DrawFace(IGraphicsDevice device, SkyEffect effect, IEffectPass pass, IRenderTarget face)
    {
        effect.SkyStep.SetValue(1f / face.Width);
        device.DrawPicture(pass, face, ColorBlendEquations.Opaque, false);
    }

    private static void Release(ITexture cube)
    {
        if (!cube.IsDisposed)
        {
            cube.Dispose();
        }
    }
}
