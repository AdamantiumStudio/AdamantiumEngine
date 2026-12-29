using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Finds one gesture in what is done on a view, and tells of each step of it.</summary>
public static unsafe class UIGestureRecognizer
{
    private static readonly IntPtr InitWithTargetSelector = ObjCRuntime.RegisterSelector("initWithTarget:action:");
    private static readonly IntPtr StateSelector = ObjCRuntime.RegisterSelector("state");
    private static readonly IntPtr LocationSelector = ObjCRuntime.RegisterSelector("locationInView:");
    private static readonly IntPtr ModifierFlagsSelector = ObjCRuntime.RegisterSelector("modifierFlags");
    private static readonly IntPtr SetTouchTypesSelector = ObjCRuntime.RegisterSelector("setAllowedTouchTypes:");
    private static readonly IntPtr SetCancelsTouchesSelector = ObjCRuntime.RegisterSelector("setCancelsTouchesInView:");
    private static readonly IntPtr SetDelegateSelector = ObjCRuntime.RegisterSelector("setDelegate:");

    /// <summary>A recognizer, owned by the caller, that sends <paramref name="action"/> with itself at each step to
    /// <paramref name="target"/>, which it does not retain.</summary>
    public static IntPtr Create(IntPtr recognizerClass, IntPtr target, string action) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(
            NSObject.Alloc(recognizerClass), InitWithTargetSelector, target, ObjCRuntime.RegisterSelector(action));

    /// <summary>How far the gesture has come.</summary>
    public static UIGestureRecognizerState StateOf(IntPtr recognizer) =>
        (UIGestureRecognizerState)NSObject.SendForInteger(recognizer, StateSelector);

    /// <summary>Where the gesture is on <paramref name="view"/>; the pointer for one made on a trackpad.</summary>
    public static CGPoint LocationIn(IntPtr recognizer, IntPtr view) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGPoint>)ObjCRuntime.MessageSend)(recognizer, LocationSelector,
            view);

    /// <summary>The keys held along with the gesture.</summary>
    public static UIKeyModifierFlags ModifierFlagsOf(IntPtr recognizer) =>
        (UIKeyModifierFlags)NSObject.SendForInteger(recognizer, ModifierFlagsSelector);

    /// <summary>Has the gesture made of touches of <paramref name="types"/> alone; with none, only of what is no touch,
    /// as scrolling on a trackpad.</summary>
    public static void SetTouchTypes(IntPtr recognizer, params ReadOnlySpan<UITouchType> types)
    {
        Span<IntPtr> numbers = stackalloc IntPtr[types.Length];
        for (var index = 0; index < types.Length; index++)
        {
            numbers[index] = NSNumber.Create((nint)types[index]);
        }

        NSObject.Send(recognizer, SetTouchTypesSelector, NSArray.Create(numbers));
    }

    /// <summary>Leaves the touches to the view while the gesture goes on, instead of canceling them.</summary>
    public static void LeaveTouches(IntPtr recognizer) => NSObject.Send(recognizer, SetCancelsTouchesSelector, false);

    /// <summary>Sets whom it asks about itself, as whether it may go on together with another; not retained.</summary>
    public static void SetDelegate(IntPtr recognizer, IntPtr asked) =>
        NSObject.Send(recognizer, SetDelegateSelector, asked);
}
