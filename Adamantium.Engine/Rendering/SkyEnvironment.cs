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
    private SkyCubes cubes;
    private int views;
    private bool removed;

    private SkyEnvironment(Scene scene)
    {
        scene.Removed += (_, _) => Release();
        if (scene.World.Satellites.TryGet<IUniverse>(out var universe))
        {
            universe.ShuttingDown += (_, _) => Release();
        }
    }

    /// <summary>The sky environment of <paramref name="scene"/>, made with the first view that asks.</summary>
    public static SkyEnvironment Of(Scene scene) => scene.Satellites.GetOrAdd(() => new SkyEnvironment(scene));

    /// <summary>The cubes the frame <paramref name="device"/> is recording reads for <paramref name="sky"/>: made in it
    /// by <paramref name="effect"/> when there were none of that sky, else waited for when another view's frame made them.
    /// None once the scene is removed.</summary>
    public SkyCubes TakeCubes(IGraphicsDevice device, SkyEffect effect, SkyKind sky)
    {
        lock (sync)
        {
            if (removed)
            {
                return null;
            }

            var home = device.MainDevice.ResourceLoaderDevice ?? device;
            if (cubes is { IsDisposed: false } && cubes.Sky == sky && ReferenceEquals(cubes.Home, home))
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

    /// <summary>A view starts taking the scene's sky.</summary>
    public void Join()
    {
        lock (sync)
        {
            views++;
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
            removed = true;
            LetGo(cubes?.Home);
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
