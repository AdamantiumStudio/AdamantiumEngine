using System;

namespace Adamantium.IOS.UIKit;

/// <summary>The keys held along with another.</summary>
[Flags]
public enum UIKeyModifierFlags : long
{
    None = 0,
    CapsLock = 1 << 16,
    Shift = 1 << 17,
    Control = 1 << 18,
    Option = 1 << 19,
    Command = 1 << 20,
    NumericPad = 1 << 21
}
