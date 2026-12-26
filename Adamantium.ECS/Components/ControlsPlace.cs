using System;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>Marks its entity as the place a plate of the entity above it stands at: moved and turned in an editor as any
/// entity is, and saved in that entity's model under <see cref="Key"/>.</summary>
[ViewModel]
public partial class ControlsPlace : Component
{
    /// <summary>Which plate stands here: one place for each plate of the entity above.</summary>
    [Bindable] private string key;

    /// <summary>Whether its model's edits hold it: one only made where the game's code puts its plate goes with that code.
    /// </summary>
    [Bindable] private bool isSaved;

    /// <summary>The place of the plate <paramref name="plate"/> under <paramref name="owner"/>; null for none yet.</summary>
    public static Entity Find(Entity owner, string plate)
    {
        ArgumentNullException.ThrowIfNull(owner);
        foreach (var child in owner.Dependencies)
        {
            if (child.GetComponent<ControlsPlace>() is { } place && string.Equals(place.Key, plate, StringComparison.Ordinal))
            {
                return child;
            }
        }

        return null;
    }

    /// <summary>A new place of the plate <paramref name="plate"/> under <paramref name="owner"/>, at its point, named by
    /// the plate's own name, without the namespace and the types it is nested in.</summary>
    public static Entity MakeUnder(Entity owner, string plate)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(plate);
        var entity = new Entity(owner, plate[(plate.LastIndexOfAny(['.', '+']) + 1)..]);
        entity.AddComponent(new ControlsPlace { Key = plate });
        return entity;
    }

    /// <summary>Stands the plate <paramref name="plate"/> of <paramref name="owner"/> where <paramref name="edits"/> keep
    /// it: its place found or made, and moved there.</summary>
    public static Entity Stand(Entity owner, string plate, ControlsPlaceEdits edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var entity = Find(owner, plate) ?? MakeUnder(owner, plate);
        entity.Transform.Position = new WorldPosition(edits.Position.As<double>());
        entity.Transform.Rotation = edits.Rotation.As<double>();
        entity.GetComponent<ControlsPlace>().IsSaved = true;
        return entity;
    }

    /// <summary>Where <paramref name="place"/> stands against the entity above it, as a model's edits keep it.</summary>
    public static ControlsPlaceEdits EditsOf(Entity place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return new ControlsPlaceEdits
        {
            Position = place.Transform.Position.ToVector().As<float>(), Rotation = place.Transform.Rotation.As<float>()
        };
    }
}
