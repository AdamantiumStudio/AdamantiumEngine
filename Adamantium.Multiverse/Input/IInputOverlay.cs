namespace Adamantium.Multiverse.Input;

/// <summary>
/// What is shown over the scene of a universe's outputs - its controls - reading their pointer and keyboard first: each
/// frame, right after the outputs' input comes in and before the universe's actions and services read it. What it is over
/// or holds it takes (<see cref="InputWormhole.TakePointer"/>), the keys while one of its fields has the focus too
/// (<see cref="InputWormhole.TakeKeyboard"/>), and the game, the camera and the tools do not get them. A universe has one
/// among its satellites, or none.
/// </summary>
public interface IInputOverlay
{
    /// <summary>Reads the outputs' pointer and keyboard events of this frame (<see cref="InputWormhole.PointerEvents"/>,
    /// <see cref="InputWormhole.KeyboardEvents"/>), on the universe's thread.</summary>
    void ReadInput();
}
