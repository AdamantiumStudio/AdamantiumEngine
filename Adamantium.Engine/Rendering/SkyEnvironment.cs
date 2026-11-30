using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;

namespace Adamantium.Engine.Rendering;

/// <summary>A scene's environment map, one for every view of the scene, made by the first view to find it not of the
/// scene's sky. It is on the device every universe shares textures on, so it is let go of when the last view of the scene
/// leaves, the scene is removed, or its universe stops.</summary>
internal sealed class SkyEnvironment
{
    private readonly object sync = new();
    private readonly Scene scene;
    private readonly EventHandler sceneRemoved;
    private readonly EventHandler<EventArgs> universeStopping;
    private IUniverse universe;
    private EnvironmentMap map;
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

    /// <summary>The environment map the frame <paramref name="device"/> is recording reads for <paramref name="sky"/>:
    /// made in it by <paramref name="effect"/> when there was none of that sky, else waited for when another view's frame
    /// made it. None once the scene is removed or its universe stops.</summary>
    public EnvironmentMap TakeMap(IGraphicsDevice device, SkyEffect effect, SkyKind sky)
    {
        lock (sync)
        {
            if (removed)
            {
                return null;
            }

            var home = device.MainDevice.ResourceLoaderDevice ?? device;
            var made = map is { IsDisposed: false } && (map.IsMade || sky == SkyKind.None);
            if (made && map.Sky == sky && ReferenceEquals(map.Home, home))
            {
                map.Await(device);
                return map;
            }

            LetGo(home);
            map = new EnvironmentMap(home, sky);
            if (sky != SkyKind.None)
            {
                map.Make(device, effect);
            }

            return map;
        }
    }

    /// <summary>A view starts taking the scene's environment map; the first to join starts watching for the scene's
    /// removal and its universe's stop.</summary>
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

    /// <summary>A view stops taking the scene's environment map: the last to leave lets go of it.</summary>
    public void Leave()
    {
        lock (sync)
        {
            views--;
            if (views == 0)
            {
                LetGo(map?.Home);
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
        LetGo(map?.Home);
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

    // The map there was, once no frame in flight reads it - unless it was on a device other than home, one made anew
    // since, which it went with.
    private void LetGo(IGraphicsDevice home)
    {
        if (map is { IsDisposed: false } old && ReferenceEquals(old.Home, home))
        {
            old.Retire();
        }

        map = null;
    }
}
