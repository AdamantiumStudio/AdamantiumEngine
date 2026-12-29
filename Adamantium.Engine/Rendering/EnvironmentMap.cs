using System;
using Adamantium.ECS;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Multiverse;

namespace Adamantium.Engine.Rendering;

/// <summary>A scene's sky - its skybox, or one drawn otherwise - as its PBR surfaces take light from it - a cube of the
/// light round each normal and one of what is mirrored at each roughness - shared by every view of the scene: the first
/// that needs them draws them, the others wait for them.</summary>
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
    private TimelineSemaphore timeline;
    private ulong madeAt;
    private object source;
    private long version;
    private TextureCube irradiance;
    private TextureCube reflection;

    // Nothing is watched until a view takes it: two views at once may each make one, and only one stays.
    public EnvironmentMap(Scene scene)
    {
        this.scene = scene;
        sceneRemoved = (_, _) => Release();
        universeStopping = (_, _) => Release();
    }

    /// <summary>The cubes of <paramref name="sky"/>, its look <paramref name="look"/> or a newer one, the frame
    /// <paramref name="device"/> is recording reads. True when they are new: that frame draws them, before its pass,
    /// and signals them made as it is submitted; else, when another view's frame made them, this one waits for them.
    /// None once the scene is removed or its universe stops.</summary>
    public bool Take(IGraphicsDevice device, object sky, long look, out ITexture irradianceCube,
        out ITexture reflectionCube)
    {
        lock (sync)
        {
            Watch();
            irradianceCube = null;
            reflectionCube = null;
            if (released)
            {
                return false;
            }

            var shared = device.MainDevice.ResourceLoaderDevice ?? device;
            if (!ReferenceEquals(home, shared))
            {
                LetGo();
                home = shared;
                timeline = new TimelineSemaphore(home, "Environment map timeline");
                madeAt = 0;
            }

            var made = irradiance == null || !ReferenceEquals(source, sky) || look > version;
            if (made)
            {
                Make(device, sky, look);
            }
            else
            {
                Await(device);
            }

            irradianceCube = irradiance;
            reflectionCube = reflection;
            return made;
        }
    }

    /// <summary>Lets go of the cubes, once no frame in flight reads them: the scene has no sky now.</summary>
    public void Clear()
    {
        lock (sync)
        {
            RetireCubes();
        }
    }

    // New cubes for the frame being recorded to draw, which signals them made as it is submitted; the cubes of the sky
    // before let go of once no frame in flight reads them.
    private void Make(IGraphicsDevice device, object sky, long look)
    {
        RetireCubes();
        source = sky;
        version = look;
        irradiance = TextureCube.New(home, IrradianceWidth, 1, PixelFormat.R16G16B16A16_SFLOAT, "Environment light");
        reflection = TextureCube.New(home, ReflectionWidth, ReflectionLevels, PixelFormat.R16G16B16A16_SFLOAT,
            "Environment reflections");
        madeAt++;
        device.SignalTimeline(timeline, madeAt);
    }

    // The frame being recorded waits for the cubes to be made, unless the GPU has made them already.
    private void Await(IGraphicsDevice device)
    {
        if (timeline.Value < madeAt)
        {
            // The rays sent ahead of the lit passes read them too, and so do passes that light their vertices.
            device.WaitForTimeline(timeline, madeAt, PipelineStages.VertexShader | PipelineStages.FragmentShader
                | PipelineStages.ComputeShader);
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
}
