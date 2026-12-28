using Adamantium.ECS;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Tools;

/// <summary>Places of its own that what a <see cref="PlacementTool"/> places is drawn to, whatever lies under the
/// pointer.</summary>
public interface IPlacementSnap
{
    /// <summary>The place a pointer casting <paramref name="ray"/> over <paramref name="scene"/> draws what is placed
    /// to; false for none, which leaves it on the surface under the pointer.</summary>
    bool TrySnap(Scene scene, in PickRay ray, out WorldPosition point);
}
