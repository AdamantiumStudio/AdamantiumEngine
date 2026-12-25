using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A key of a keyboard attached to the device, as it is pressed.</summary>
public static class UIKey
{
    private static readonly IntPtr KeyCodeSelector = ObjCRuntime.RegisterSelector("keyCode");
    private static readonly IntPtr ModifierFlagsSelector = ObjCRuntime.RegisterSelector("modifierFlags");
    private static readonly IntPtr CharactersSelector = ObjCRuntime.RegisterSelector("characters");
    private static readonly IntPtr PlainCharactersSelector =
        ObjCRuntime.RegisterSelector("charactersIgnoringModifiers");

    /// <summary>Where the key is on the keyboard: its usage in the HID keyboard page.</summary>
    public static uint UsageOf(IntPtr key) => (uint)NSObject.SendForInteger(key, KeyCodeSelector);

    /// <summary>What is held along with the key.</summary>
    public static UIKeyModifierFlags ModifierFlagsOf(IntPtr key) =>
        (UIKeyModifierFlags)NSObject.SendForInteger(key, ModifierFlagsSelector);

    /// <summary>What the key types; empty for one that types nothing.</summary>
    public static string CharactersOf(IntPtr key) => NSString.ToManaged(NSObject.Send(key, CharactersSelector));

    /// <summary>What it would type with nothing but Shift held.</summary>
    public static string PlainCharactersOf(IntPtr key) =>
        NSString.ToManaged(NSObject.Send(key, PlainCharactersSelector));
}
