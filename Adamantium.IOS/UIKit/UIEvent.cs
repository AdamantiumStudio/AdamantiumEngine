using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What the touches of one moment came with.</summary>
public static class UIEvent
{
    private static readonly IntPtr ButtonMaskSelector = ObjCRuntime.RegisterSelector("buttonMask");
    private static readonly IntPtr ModifierFlagsSelector = ObjCRuntime.RegisterSelector("modifierFlags");

    /// <summary>The buttons of the mouse or the trackpad that are held.</summary>
    public static UIEventButtonMask ButtonsOf(IntPtr uiEvent) =>
        (UIEventButtonMask)NSObject.SendForInteger(uiEvent, ButtonMaskSelector);

    /// <summary>The keys held.</summary>
    public static UIKeyModifierFlags ModifierFlagsOf(IntPtr uiEvent) =>
        (UIKeyModifierFlags)NSObject.SendForInteger(uiEvent, ModifierFlagsSelector);
}
