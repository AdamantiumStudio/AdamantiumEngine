using System;
using System.Collections.Generic;
using Adamantium.ECS.Components;

namespace Adamantium.ECS;

/// <summary>Which of a scene's cameras a game is seen through.</summary>
public static class GameCameras
{
    /// <summary>The camera a game on <paramref name="scene"/> starts with: the one hung on what the player is in charge
    /// of (<see cref="Scene.PlayerControlled"/>), else the first in the scene's trees, depth first; null when it has
    /// none. Those
    /// <paramref name="isOwn"/> tells are an output's own do not count.</summary>
    public static Camera FindGameCamera(this Scene scene, Predicate<Camera> isOwn)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(isOwn);
        var pending = new Stack<Entity>();
        if (scene.PlayerControlled is { } played)
        {
            pending.Push(played.Owner);
            if (FindFirst(pending, isOwn) is { } its)
            {
                return its;
            }
        }

        PushReversed(pending, scene.RootEntities);
        return FindFirst(pending, isOwn);
    }

    private static Camera FindFirst(Stack<Entity> pending, Predicate<Camera> isOwn)
    {
        while (pending.TryPop(out var entity))
        {
            if (entity.GetComponent<Camera>() is { } camera && !isOwn(camera))
            {
                return camera;
            }

            PushReversed(pending, entity.Dependencies);
        }

        return null;
    }

    private static void PushReversed(Stack<Entity> pending, IReadOnlyList<Entity> entities)
    {
        for (var index = entities.Count - 1; index >= 0; index--)
        {
            pending.Push(entities[index]);
        }
    }
}
