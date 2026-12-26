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

    private static readonly IntPtr SupportsScenesSelector = ObjCRuntime.RegisterSelector("supportsMultipleScenes");
    private static readonly IntPtr SetDelegateSelector = ObjCRuntime.RegisterSelector("setDelegate:");
    private static readonly IntPtr ActivateSelector =
        ObjCRuntime.RegisterSelector("activateSceneSessionForRequest:errorHandler:");
    private static readonly IntPtr DestroySelector =
        ObjCRuntime.RegisterSelector("requestSceneSessionDestruction:options:errorHandler:");

    /// <summary>The method of the application's delegate told of the sessions the user closed, an NSSet of them; of
    /// those closed while the application did not run, as it starts.</summary>
    public const string DiscardMethod = "application:didDiscardSceneSessions:";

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

        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(Shared,
            OpenSelector, url, NSDictionary.Create([], []), IntPtr.Zero);
        return true;
    }

    /// <summary>Whether the application can have more scenes than one: the device can, and the Info.plist says so.
    /// </summary>
    public static bool SupportsMultipleScenes => NSObject.SendForBoolean(Shared, SupportsScenesSelector);

    /// <summary>Has the application tell <paramref name="told"/>, which it does not retain, of itself
    /// (UIApplicationDelegate).</summary>
    public static void SetDelegate(IntPtr told) => NSObject.Send(Shared, SetDelegateSelector, told);

    /// <summary>Brings the scene of <paramref name="request"/> (<see cref="UISceneSessionActivationRequest"/>) in front
    /// of the user, one not there yet told of by <see cref="UIScene.WillConnectNotification"/>.
    /// <paramref name="onFailed"/>, a block taking an NSError or none, is called when there will be no scene.</summary>
    public static void ActivateScene(IntPtr request, IntPtr onFailed) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(Shared, ActivateSelector,
            request, onFailed);

    /// <summary>Closes the scene of <paramref name="session"/>, and takes it out of the application switcher.</summary>
    public static void CloseScene(IntPtr session) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(Shared,
            DestroySelector, session, IntPtr.Zero, IntPtr.Zero);

    private static IntPtr Shared => NSObject.Send(Class, SharedApplicationSelector);

    [DllImport(UIKitFramework.Path)]
    private static extern int UIApplicationMain(int count, IntPtr arguments, IntPtr principalClass,
        IntPtr delegateClass);
}
