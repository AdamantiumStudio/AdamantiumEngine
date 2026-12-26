using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What the touches of one moment came with.</summary>
public static unsafe class UIEvent
{
    private static readonly IntPtr ButtonMaskSelector = ObjCRuntime.RegisterSelector("buttonMask");
    private static readonly IntPtr ModifierFlagsSelector = ObjCRuntime.RegisterSelector("modifierFlags");
    private static readonly IntPtr CoalescedSelector = ObjCRuntime.RegisterSelector("coalescedTouchesForTouch:");

    /// <summary>The buttons of the mouse or the trackpad that are held.</summary>
    public static UIEventButtonMask ButtonsOf(IntPtr uiEvent) =>
        (UIEventButtonMask)NSObject.SendForInteger(uiEvent, ButtonMaskSelector);

    /// <summary>The keys held.</summary>
    public static UIKeyModifierFlags ModifierFlagsOf(IntPtr uiEvent) =>
        (UIKeyModifierFlags)NSObject.SendForInteger(uiEvent, ModifierFlagsSelector);

    /// <summary>All that <paramref name="touch"/> did since the event before, as an NSArray of touches, a copy of it the
    /// last: a pencil does more in a frame than a view is told of.</summary>
    public static IntPtr CoalescedTouchesOf(IntPtr uiEvent, IntPtr touch) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(uiEvent, CoalescedSelector,
            touch);
}
