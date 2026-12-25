namespace Adamantium.IOS.UIKit;

/// <summary>What touches.</summary>
public enum UITouchType
{
    /// <summary>A finger on the display.</summary>
    Direct = 0,

    /// <summary>A finger elsewhere, as on a remote control.</summary>
    Indirect = 1,

    /// <summary>The Apple Pencil.</summary>
    Pencil = 2,

    /// <summary>A mouse or a trackpad, while its button is held.</summary>
    IndirectPointer = 3
}
