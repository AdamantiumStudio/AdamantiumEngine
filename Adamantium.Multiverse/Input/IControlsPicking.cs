using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.Multiverse.Input;

/// <summary>The entities the plates over a universe's outputs stand for, for an editor to select a plate: its place
/// (<see cref="ControlsPlace"/>) or its entity. A satellite of the universe, or none.</summary>
public interface IControlsPicking
{
    /// <summary>Whether a plate is drawn at <paramref name="pixel"/> of <paramref name="camera"/>'s output, and the
    /// entity of the topmost one.</summary>
    bool TryPickAt(CameraBase camera, Vector2F pixel, out Entity entity);

    /// <summary>The entities of the plates inside the frame from <paramref name="min"/> to <paramref name="max"/>, or
    /// touching it when <paramref name="crossing"/>, each once into <paramref name="into"/>.</summary>
    void PickIn(CameraBase camera, Vector2F min, Vector2F max, bool crossing, List<Entity> into);
}
