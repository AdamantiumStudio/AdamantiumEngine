using System;
using Adamantium.ECS;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>A scene's skybox as its PBR surfaces take light from it - a cube of the light round each normal and one of
/// what is mirrored at each roughness - shared by every view of the scene and made by the first that needs it.</summary>
internal sealed class EnvironmentMap
{
    // The light round a normal changes slowly and is small; the mirrored skybox is sharp at its first level.
    private const uint IrradianceWidth = 32;
    private const uint ReflectionWidth = 128;
    private const uint ReflectionLevels = 6;

    private readonly object sync = new();
    private readonly Scene scene;
    private readonly EventHandler sceneRemoved;
    private readonly EventHandler<EventArgs> universeStopping;
    private IUniverse universe;
    private bool watching;
    private bool released;
    private IGraphicsDevice home;
    private Timeline timeline;
    private ulong madeAt;
    private ITexture source;
    private TextureCube irradiance;
    private TextureCube reflection;

    // Nothing is watched until a view takes it: two views at once may each make one, and only one is kept.
    public EnvironmentMap(Scene scene)
    {
        this.scene = scene;
        sceneRemoved = (_, _) => Release();
        universeStopping = (_, _) => Release();
    }

    /// <summary>The cubes of <paramref name="skybox"/> the frame <paramref name="device"/> is recording reads: made in it
    /// by <paramref name="effect"/> when the map was not of that skybox, else waited for when another view's frame made
    /// them. None once the scene is removed or its universe stops.</summary>
    public void Take(IGraphicsDevice device, SkyboxEffect effect, ITexture skybox, out ITexture irradianceCube,
        out ITexture reflectionCube)
    {
        lock (sync)
        {
            Watch();
            irradianceCube = null;
            reflectionCube = null;
            if (released)
            {
                return;
            }

            var shared = device.MainDevice.ResourceLoaderDevice ?? device;
            if (!ReferenceEquals(home, shared))
            {
                LetGo();
                home = shared;
                timeline = new Timeline(home);
                madeAt = 0;
            }

            if (irradiance != null && ReferenceEquals(source, skybox))
            {
                Await(device);
            }
            else
            {
                Make(device, effect, skybox);
            }

            irradianceCube = irradiance;
            reflectionCube = reflection;
        }
    }

    /// <summary>Lets go of the cubes, once no frame in flight reads them: the scene has no skybox now.</summary>
    public void Clear()
    {
        lock (sync)
        {
            RetireCubes();
        }
    }

    // New cubes drawn in the frame being recorded, before its pass, which then signals them made; the cubes of the skybox
    // before let go of once no frame in flight reads them.
    private void Make(IGraphicsDevice device, SkyboxEffect effect, ITexture skybox)
    {
        RetireCubes();
        source = skybox;
        irradiance = TextureCube.New(home, IrradianceWidth, 1, Format.R16G16B16A16_SFLOAT, "Environment light");
        reflection = TextureCube.New(home, ReflectionWidth, ReflectionLevels, Format.R16G16B16A16_SFLOAT,
            "Environment reflections");
        effect.Skybox.SetResource(skybox);
        effect.SkyboxSampler.SetResource(SamplerStates.LinearClampToEdge);
        effect.Roughness.SetValue(0f);
        effect.FaceStep.SetValue(1f / IrradianceWidth);
        device.DrawPicture(effect.SkyboxIrradiancePass, irradiance, 0);
        for (var level = 0u; level < ReflectionLevels; level++)
        {
            effect.Roughness.SetValue(level / (float)(ReflectionLevels - 1));
            effect.FaceStep.SetValue(1f / Math.Max(1u, ReflectionWidth >> (int)level));
            device.DrawPicture(effect.SkyboxReflectionPass, reflection, level);
        }

        madeAt++;
        device.AddSignalSemaphore(timeline.Semaphore, madeAt);
    }

    // The frame being recorded waits for the cubes to be made, unless the GPU has made them already.
    private void Await(IGraphicsDevice device)
    {
        if (device.TimelineValueOf(timeline.Semaphore) < madeAt)
        {
            device.AddWaitSemaphore(timeline.Semaphore, PipelineStageFlagBits2.FragmentShaderBit, madeAt);
        }
    }

    // The first view to take the map starts watching for the scene's removal and its universe's stop.
    private void Watch()
    {
        if (watching || released)
        {
            return;
        }

        watching = true;
        scene.Removed += sceneRemoved;
        if (scene.World.Satellites.TryGet(out universe))
        {
            universe.ShuttingDown += universeStopping;
        }

        if (scene.IsRemoved)
        {
            ReleaseWhileLocked();
        }
    }

    private void Release()
    {
        lock (sync)
        {
            ReleaseWhileLocked();
        }
    }

    private void ReleaseWhileLocked()
    {
        released = true;
        LetGo();
        if (!watching)
        {
            return;
        }

        watching = false;
        scene.Removed -= sceneRemoved;
        if (universe != null)
        {
            universe.ShuttingDown -= universeStopping;
            universe = null;
        }
    }

    // The cubes and the timeline, once no frame in flight reads them - unless their device went first, taking them.
    private void LetGo()
    {
        RetireCubes();
        Retire(timeline);
        timeline = null;
        home = null;
    }

    private void RetireCubes()
    {
        Retire(irradiance);
        Retire(reflection);
        irradiance = null;
        reflection = null;
        source = null;
    }

    private void Retire(GraphicsResource resource)
    {
        if (resource is { IsDisposed: false })
        {
            home.AddToDeferDisposeQueue(resource);
        }
    }

    // The map's timeline as a resource of its device, so it goes with the device if the device goes first.
    private sealed class Timeline : GraphicsResource
    {
        public Timeline(IGraphicsDevice home) : base(home, "Environment map timeline")
        {
            Semaphore = home.CreateTimelineSemaphore();
        }

        public Semaphore Semaphore { get; }

        protected override void Dispose(bool disposeManagedResources)
        {
            if (disposeManagedResources)
            {
                GraphicsDevice.Destroy(Semaphore);
            }

            base.Dispose(disposeManagedResources);
        }
    }
}
