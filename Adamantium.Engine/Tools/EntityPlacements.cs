using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;

namespace Adamantium.Engine.Tools;

/// <summary>The numbers an entity's <see cref="IPlacesEntity"/> components place it by, as they stood at one moment.</summary>
public readonly struct EntityPlacements : IEquatable<EntityPlacements>
{
    private readonly List<Placed> _placed;

    private EntityPlacements(List<Placed> placed)
    {
        _placed = placed;
    }

    /// <summary>Those of <paramref name="entity"/> now; none for one that nothing places.</summary>
    public static EntityPlacements Of(Entity entity)
    {
        List<Placed> placed = null;
        foreach (var component in entity.Components)
        {
            if (component is IPlacesEntity by)
                (placed ??= []).Add(new Placed(by, by.Placement));
        }

        return new EntityPlacements(placed);
    }

    /// <summary>Has the numbers of all that places <paramref name="entity"/> follow the turn it was just given.</summary>
    public static void FollowTurn(Entity entity)
    {
        foreach (var component in entity.Components)
            (component as IPlacesEntity)?.FollowTurn();
    }

    /// <summary>Has the numbers of all that places <paramref name="moved"/>, just put under another entity, and what it holds keep them where they stand.</summary>
    public static void HoldPlace(Entity moved)
    {
        moved.TraverseInDepth(static entity =>
        {
            foreach (var component in entity.Components)
                (component as IPlacesEntity)?.HoldPlace();
        });
    }

    /// <summary>Gives the components their numbers back.</summary>
    public void Restore()
    {
        if (_placed == null)
            return;

        foreach (var each in _placed)
            each.By.Placement = each.Numbers;
    }

    public bool Equals(EntityPlacements other)
    {
        var count = _placed?.Count ?? 0;
        if (count != (other._placed?.Count ?? 0))
            return false;

        for (var i = 0; i < count; i++)
        {
            if (_placed![i] != other._placed![i])
                return false;
        }

        return true;
    }

    public override bool Equals(object obj) => obj is EntityPlacements other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var each in _placed ?? [])
            hash.Add(each);

        return hash.ToHashCode();
    }

    public static bool operator ==(EntityPlacements left, EntityPlacements right) => left.Equals(right);

    public static bool operator !=(EntityPlacements left, EntityPlacements right) => !left.Equals(right);

    private readonly record struct Placed(IPlacesEntity By, object Numbers);
}
