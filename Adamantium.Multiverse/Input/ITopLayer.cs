using Adamantium.Mathematics;

namespace Adamantium.Multiverse.Input;

/// <summary>What a universe draws over everything on its outputs, the controls too - an editor's orientation cube. Where
/// it covers the pointer, the controls (<see cref="IInputOverlay"/>) leave the pointer to it. A service of the world.</summary>
public interface ITopLayer
{
    /// <summary>Whether it covers <paramref name="pixel"/> of <paramref name="output"/>'s surface and takes a press there,
    /// <paramref name="held"/> held as the pointer came there.</summary>
    bool Covers(UniverseOutput output, Vector2F pixel, ModifierKeys held);
}
