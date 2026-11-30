using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;

namespace Adamantium.Engine.Rendering;

/// <summary>A scene's sky as its PBR surfaces take its light: one set of cubes for every view of the scene, made by the
/// first view to find them not of the scene's sky. The cubes are on the device every universe shares textures on, so they
/// are let go of when the last view of the scene leaves, the scene is removed, or its universe stops.</summary>
internal sealed class SkyEnvironment
{
    private readonly object sync = new();
    private readonly Scene scene;
    private readonly EventHandler sceneRemoved;
    private readonly EventHandler<EventArgs> universeStopping;
    private IUniverse universe;
    private SkyCubes cubes;
    private int views;
    private bool watching;
    private bool removed;

    // Nothing is watched until a view joins: two views at once may each make one, and only one is kept.
    private SkyEnvironment(Scene scene)
    {
        this.scene = scene;
        sceneRemoved = (_, _) => Release();
        universeStopping = (_, _) => Release();
    }

    /// <summary>The sky environment of <paramref name="scene"/>, made with the first view that asks.</summary>
    public static SkyEnvironment Of(Scene scene) => scene.Satellites.GetOrAdd(() => new SkyEnvironment(scene));

    /// <summary>The cubes the frame <paramref name="device"/> is recording reads for <paramref name="sky"/>: made in it
    /// by <paramref name="effect"/> when there were none of that sky, else waited for when another view's frame made them.
    /// None once the scene is removed or its universe stops.</summary>
    public SkyCubes TakeCubes(IGraphicsDevice device, SkyEffect effect, SkyKind sky)
    {
        lock (sync)
        {
            if (removed)
            {
                return null;
            }

            var home = device.MainDevice.ResourceLoaderDevice ?? device;
            var made = cubes is { IsDisposed: false } && (cubes.IsMade || sky == SkyKind.None);
            if (made && cubes.Sky == sky && ReferenceEquals(cubes.Home, home))
            {
                cubes.Await(device);
                return cubes;
            }

            LetGo(home);
            cubes = new SkyCubes(home, sky);
            if (sky != SkyKind.None)
            {
                cubes.Make(device, effect);
            }

            return cubes;
        }
    }

    /// <summary>A view starts taking the scene's sky; the first to join starts watching for the scene's removal and its
    /// universe's stop.</summary>
    public void Join()
    {
        lock (sync)
        {
            views++;
            if (watching || removed)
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
    }

    /// <summary>A view stops taking the scene's sky: the last to leave lets go of the cubes.</summary>
    public void Leave()
    {
        lock (sync)
        {
            views--;
            if (views == 0)
            {
                LetGo(cubes?.Home);
            }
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
        removed = true;
        LetGo(cubes?.Home);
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

    // The cubes there were, once no frame in flight reads them - unless they were on a device other than home, one made
    // anew since, which they went with.
    private void LetGo(IGraphicsDevice home)
    {
        if (cubes is { IsDisposed: false } old && ReferenceEquals(old.Home, home))
        {
            old.Retire();
        }

        cubes = null;
    }
}
