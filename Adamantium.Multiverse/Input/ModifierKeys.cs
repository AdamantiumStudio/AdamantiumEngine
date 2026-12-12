namespace Adamantium.Multiverse.Input;

/// <summary>The modifier keys held as an input event happened, either side.</summary>
[Flags]
public enum ModifierKeys
{
    None = 0,
    Alt = 1,

    /// <summary>Control, or Command on a Mac.</summary>
    Control = 2,

    Shift = 4,

    /// <summary>The Windows key, or Control on a Mac.</summary>
    Meta = 8
}
