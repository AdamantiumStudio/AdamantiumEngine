namespace Adamantium.Multiverse.Input;

/// <summary>Which gamepad a device is, where its maker's numbers tell: what it looks like, and what it has beside the
/// buttons all have.</summary>
public enum GamepadModel
{
    /// <summary>Not known: its <see cref="GamepadFace"/> says what is printed on it.</summary>
    Unknown,

    /// <summary>An Xbox gamepad with no paddles.</summary>
    Xbox,

    /// <summary>An Xbox Elite of either series: four paddles under the hands.</summary>
    XboxElite,

    /// <summary>The PlayStation 4's.</summary>
    DualShock4,

    /// <summary>The PlayStation 5's.</summary>
    DualSense,
}
