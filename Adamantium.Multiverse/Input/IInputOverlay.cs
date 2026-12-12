namespace Adamantium.Multiverse.Input;

/// <summary>
/// What is shown over the scene of a universe's outputs - its controls - reading their pointer first: each frame, right
/// after the outputs' input comes in and before the universe's actions and services read it. What it is over or holds it
/// takes (<see cref="InputWormhole.TakePointer"/>), and the game, the camera and the tools do not get it. A universe has
/// one among its satellites, or none.
/// </summary>
public interface IInputOverlay
{
    /// <summary>Reads the outputs' pointer events of this frame (<see cref="InputWormhole.PointerEvents"/>), on the
    /// universe's thread.</summary>
    void ReadInput();
}
