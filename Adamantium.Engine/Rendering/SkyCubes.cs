using Adamantium.ECS;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>The cubes a scene's PBR surfaces take one kind of sky's light from: its light round each normal, and the sky
/// mirrored at each roughness, a rougher one at each smaller level. One view makes them in its frame, which signals their
/// timeline once the GPU has; the frame of any other view - each goes to a queue of its own - waits for that before it
/// reads them. Let go of whole, once no frame in flight reads them - or with their device, as its resource.</summary>
internal sealed class SkyCubes : GraphicsResource
{
    // The light round a normal changes slowly and is small; the mirrored sky is sharp at its first level.
    private const uint IrradianceWidth = 32;
    private const uint ReflectionWidth = 128;
    private const uint ReflectionLevels = 6;
    private const uint Faces = 6;
    private const ulong Made = 1;

    private readonly IGraphicsDevice home;
    private readonly Semaphore timeline;
    private readonly IRenderTarget[] pictureTargets = new IRenderTarget[1];
    private readonly IRenderTarget[] frameTargets = new IRenderTarget[1];
    private bool isMade;

    /// <summary>Cubes for <paramref name="sky"/> on <paramref name="home"/>, the device the scene's views share textures
    /// on; nothing in them until one view makes them.</summary>
    public SkyCubes(IGraphicsDevice home, SkyKind sky) : base(home, "Sky cubes")
    {
        this.home = home;
        Sky = sky;
        Irradiance = home.CreateCubeTarget(IrradianceWidth, 1, Format.R16G16B16A16_SFLOAT, "Sky light");
        Reflection = home.CreateCubeTarget(ReflectionWidth, ReflectionLevels, Format.R16G16B16A16_SFLOAT, "Sky mirrored");
        timeline = home.CreateTimelineSemaphore();
    }

    public SkyKind Sky { get; }

    public IGraphicsDevice Home => home;

    /// <summary>Lets go of the cubes once no frame in flight reads them.</summary>
    public void Retire()
    {
        home.AddToDeferDisposeQueue(this);
    }

    public ITexture Irradiance { get; }

    public ITexture Reflection { get; }

    /// <summary>Whether a view has made them: they hold the sky once the frame it made them in is done.</summary>
    public bool IsMade => isMade;

    /// <summary>Draws the sky into the cubes in the frame <paramref name="device"/> is recording, before its pass, by
    /// <paramref name="effect"/>, that frame then signalling they are made; the device's targets as they were after.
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

    /// <summary>Has the frame <paramref name="device"/> is recording wait for the cubes to be made, unless the GPU has
    /// made them already. Not for the frame that makes them, which would wait for itself.</summary>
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
        FrameDrawing.DrawPicture(device, pass, face, ColorBlendEquations.Opaque, false, pictureTargets);
    }

    private static void Release(ITexture cube)
    {
        if (!cube.IsDisposed)
        {
            cube.Dispose();
        }
    }
}
