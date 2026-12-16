using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.Multiverse.Input;

namespace Adamantium.EngineTests;

/// <summary>Plates standing for one entity over a square of an output's pixels, as the scene's controls report them.</summary>
internal sealed class PlatesUnderPixels(Entity entity, Vector2F min, Vector2F max) : IControlsPicking
{
    public bool TryPickAt(CameraBase camera, Vector2F pixel, out Entity picked)
    {
        picked = entity;
        return pixel.X >= min.X && pixel.Y >= min.Y && pixel.X <= max.X && pixel.Y <= max.Y;
    }

    public void PickIn(CameraBase camera, Vector2F frameMin, Vector2F frameMax, bool crossing, List<Entity> into)
    {
        var inside = frameMin.X <= min.X && frameMin.Y <= min.Y && frameMax.X >= max.X && frameMax.Y >= max.Y;
        var touching = frameMin.X <= max.X && frameMin.Y <= max.Y && frameMax.X >= min.X && frameMax.Y >= min.Y;
        if ((inside || (crossing && touching)) && !into.Contains(entity))
        {
            into.Add(entity);
        }
    }
}
