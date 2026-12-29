using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>The keyboard on the display.</summary>
public static unsafe class UIKeyboard
{
    /// <summary>The keyboard is about to come, to go or to change its size.</summary>
    public const string WillChangeFrameNotification = "UIKeyboardWillChangeFrameNotification";

    private static readonly IntPtr RectangleSelector = ObjCRuntime.RegisterSelector("CGRectValue");
    private static readonly IntPtr DoubleSelector = ObjCRuntime.RegisterSelector("doubleValue");
    private static readonly IntPtr IntegerSelector = ObjCRuntime.RegisterSelector("integerValue");

    /// <summary>Where on the display the keyboard will be, by its notification: below the display once hidden, and
    /// empty where the notification does not say.</summary>
    public static CGRect FrameOf(IntPtr notification)
    {
        var frame = Read(notification, "UIKeyboardFrameEndUserInfoKey");
        return frame == IntPtr.Zero
            ? default
            : ((delegate* unmanaged<IntPtr, IntPtr, CGRect>)ObjCRuntime.MessageSend)(frame, RectangleSelector);
    }

    /// <summary>How long the keyboard takes to get there, in seconds, by its notification.</summary>
    public static double DurationOf(IntPtr notification) =>
        NSObject.SendForDouble(Read(notification, "UIKeyboardAnimationDurationUserInfoKey"), DoubleSelector);

    /// <summary>How it moves there (UIViewAnimationCurve), by its notification.</summary>
    public static nint CurveOf(IntPtr notification) =>
        NSObject.SendForInteger(Read(notification, "UIKeyboardAnimationCurveUserInfoKey"), IntegerSelector);

    private static IntPtr Read(IntPtr notification, string key) =>
        NSDictionary.ValueOf(NSNotification.UserInfoOf(notification), key);
}
