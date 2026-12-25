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

    /// <summary>Where on the display the keyboard will be, by its notification: below the display once hidden, and
    /// empty where the notification does not say.</summary>
    public static CGRect FrameOf(IntPtr notification)
    {
        var frame = NSDictionary.ValueOf(NSNotification.UserInfoOf(notification), "UIKeyboardFrameEndUserInfoKey");
        return frame == IntPtr.Zero
            ? default
            : ((delegate* unmanaged<IntPtr, IntPtr, CGRect>)ObjCRuntime.MessageSend)(frame, RectangleSelector);
    }
}
