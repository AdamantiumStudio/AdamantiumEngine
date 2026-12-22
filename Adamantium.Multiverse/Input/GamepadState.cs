using Adamantium.Mathematics;

namespace Adamantium.Multiverse.Input;

/// <summary>
/// One reading of a gamepad: sticks are -1..1 with up and right positive, triggers 0..1.
/// </summary>
public struct GamepadState
{
    public bool IsConnected;

    public GamepadButton Buttons;

    public Vector2F LeftThumb;

    public Vector2F RightThumb;

    public float LeftTrigger;

    public float RightTrigger;

    /// <summary>Whether nothing is pressed, pulled or tilted.</summary>
    public readonly bool IsAtRest => Buttons == GamepadButton.None &&
        LeftThumb == Vector2F.Zero && RightThumb == Vector2F.Zero && LeftTrigger == 0 && RightTrigger == 0;
}
