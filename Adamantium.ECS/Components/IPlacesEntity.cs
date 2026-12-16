namespace Adamantium.ECS.Components;

/// <summary>A component that stands or turns its entity by numbers of its own. <see cref="Placement"/> is all of them as one value, equal while none changed: an undo step gives it back with the transform, and it has the last word.</summary>
public interface IPlacesEntity
{
    object Placement { get; set; }
}
