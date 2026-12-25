using System;

namespace Adamantium.IOS.UIKit;

/// <summary>The buttons of a mouse or a trackpad that are held.</summary>
[Flags]
public enum UIEventButtonMask
{
    None = 0,
    Primary = 1,
    Secondary = 2,

    /// <summary>The third button, a mouse's wheel pressed: UIKit has no name for it.</summary>
    Middle = 4
}
