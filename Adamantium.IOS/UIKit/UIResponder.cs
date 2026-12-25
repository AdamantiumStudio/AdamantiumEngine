using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What the keys go to: a view that is the first responder of its window.</summary>
public static unsafe class UIResponder
{
    private static readonly IntPtr BecomeFirstSelector = ObjCRuntime.RegisterSelector("becomeFirstResponder");
    private static readonly IntPtr IsFirstSelector = ObjCRuntime.RegisterSelector("isFirstResponder");
    private static readonly IntPtr ReloadInputViewsSelector = ObjCRuntime.RegisterSelector("reloadInputViews");

    /// <summary>Has the keys go to <paramref name="responder"/>, and shows the keyboard on the display for one that
    /// takes text; false when it may not.</summary>
    public static bool BecomeFirst(IntPtr responder) => NSObject.SendForBoolean(responder, BecomeFirstSelector);

    /// <summary>Whether the keys go to it.</summary>
    public static bool IsFirst(IntPtr responder) => NSObject.SendForBoolean(responder, IsFirstSelector);

    /// <summary>Has UIKit ask it anew which keyboard it wants.</summary>
    public static void ReloadInputViews(IntPtr responder) => NSObject.Send(responder, ReloadInputViewsSelector);

    /// <summary>Answers what tells of presses, pressesBegan: and the like, as UIView would: keys that type go on to
    /// the input method.</summary>
    public static void PassOnPresses(IntPtr view, IntPtr selector, IntPtr presses, IntPtr uiEvent)
    {
        var super = new ObjCSuper { Receiver = view, Superclass = UIView.Class };
        ((delegate* unmanaged<ObjCSuper*, IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSendSuper)(&super,
            selector, presses, uiEvent);
    }
}
