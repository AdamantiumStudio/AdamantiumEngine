using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>The application as UIKit runs it.</summary>
public static unsafe class UIApplication
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIApplication");
    private static readonly IntPtr SharedApplicationSelector = ObjCRuntime.RegisterSelector("sharedApplication");
    private static readonly IntPtr OpenSelector =
        ObjCRuntime.RegisterSelector("openURL:options:completionHandler:");

    /// <summary>The run loop's mode while UIKit tracks a finger (UITrackingRunLoopMode).</summary>
    public const string TrackingMode = "UITrackingRunLoopMode";

    /// <summary>Hands the main thread to UIKit, which never gives it back: what follows is told by notifications, those
    /// of <see cref="UIScene"/> first.</summary>
    public static void Main() => UIApplicationMain(0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

    /// <summary>Has the system open <paramref name="address"/> in the application it belongs to - a site in the
    /// browser, a letter in the mail. On the main thread. False when it is no address.</summary>
    public static bool Open(string address)
    {
        var url = NSURL.Parse(address);
        if (url == IntPtr.Zero)
        {
            return false;
        }

        var application = NSObject.Send(Class, SharedApplicationSelector);
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(application,
            OpenSelector, url, NSDictionary.Create([], []), IntPtr.Zero);
        return true;
    }

    [DllImport(UIKitFramework.Path)]
    private static extern int UIApplicationMain(int count, IntPtr arguments, IntPtr principalClass,
        IntPtr delegateClass);
}
