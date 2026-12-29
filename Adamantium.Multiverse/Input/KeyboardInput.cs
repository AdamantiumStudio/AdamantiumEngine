namespace Adamantium.Multiverse.Input;

public record struct KeyboardInput
{
    /// <summary>Where the key is on the keyboard: W is the key above S whatever the layout prints on it.</summary>
    public Keys Key;

    /// <summary>The key the keyboard's layout makes of it, as shortcuts read it - Z for undo where the layout has Z;
    /// <see cref="Keys.None"/> when the host does not say, and <see cref="Key"/> is read then.</summary>
    public Keys LayoutKey;

    public InputType InputType;

    /// <summary>The modifier keys held as it happened.</summary>
    public ModifierKeys Modifiers;

    /// <summary>For a press, whether the key was down already: the system repeating a key held.</summary>
    public bool IsRepeat;

    /// <summary>When it happened, in milliseconds of the host's clock; 0 when the host does not say.</summary>
    public uint Timestamp;

    /// <summary>For <see cref="InputType.Text"/>, the text typed; for a composition, the text being composed.</summary>
    public string Text;

    /// <summary>For a composition, where its own cursor stands in <see cref="Text"/>.</summary>
    public int CursorPosition;

    /// <summary>For a composition, whether the system shows <see cref="Text"/> at the caret in a window of its own;
    /// otherwise the control taking it does.</summary>
    public bool IsShownBySystem;
}
