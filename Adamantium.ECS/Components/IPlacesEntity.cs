namespace Adamantium.ECS.Components;

/// <summary>A component that stands or turns its entity by numbers of its own, whatever its transform says. <see cref="Placement"/> is all of them as one value, equal while none changed: an undo step gives it back with the transform.</summary>
public interface IPlacesEntity
{
    object Placement { get; set; }

    /// <summary>Has the numbers follow a turn just given to the entity, as a tool gives it.</summary>
    void FollowTurn();

    /// <summary>Has the numbers hold the entity where it stands, once it or what it stands under was put under another, if they would take it elsewhere there.</summary>
    void KeepPlace();
}
