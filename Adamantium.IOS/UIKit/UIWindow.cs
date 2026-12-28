using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A window in a scene, over those shown before it. Its notifications are about the window.</summary>
public static unsafe class UIWindow
{
    /// <summary>The window has the keyboard now.</summary>
    public const string DidBecomeKeyNotification = "UIWindowDidBecomeKeyNotification";

    /// <summary>The window no longer has the keyboard.</summary>
    public const string DidResignKeyNotification = "UIWindowDidResignKeyNotification";

    /// <summary>The level of what stands over the application's windows and the status bar.</summary>
    public const double AlertLevel = 2000;

    private static readonly IntPtr SetLevelSelector = ObjCRuntime.RegisterSelector("setWindowLevel:");
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIWindow");
    private static readonly IntPtr ControllerClass = UIKitFramework.GetClass("UIViewController");
    private static readonly IntPtr InitWithSceneSelector = ObjCRuntime.RegisterSelector("initWithWindowScene:");
    private static readonly IntPtr SetSceneSelector = ObjCRuntime.RegisterSelector("setWindowScene:");
    private static readonly IntPtr SetRootSelector = ObjCRuntime.RegisterSelector("setRootViewController:");
    private static readonly IntPtr RootSelector = ObjCRuntime.RegisterSelector("rootViewController");
    private static readonly IntPtr SetViewSelector = ObjCRuntime.RegisterSelector("setView:");
    private static readonly IntPtr SetHiddenSelector = ObjCRuntime.RegisterSelector("setHidden:");
    private static readonly IntPtr MakeKeyAndVisibleSelector = ObjCRuntime.RegisterSelector("makeKeyAndVisible");
    private static readonly IntPtr MakeKeySelector = ObjCRuntime.RegisterSelector("makeKeyWindow");
    private static readonly IntPtr IsKeySelector = ObjCRuntime.RegisterSelector("isKeyWindow");

    /// <summary>A new window over the whole of <paramref name="scene"/>, hidden and owned by the caller.</summary>
    public static IntPtr Create(IntPtr scene) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(Class),
            InitWithSceneSelector, scene);

    /// <summary>Moves the window to another scene, or out of any with none.</summary>
    public static void SetScene(IntPtr window, IntPtr scene) => NSObject.Send(window, SetSceneSelector, scene);

    /// <summary>Fills the window with <paramref name="view"/>, turned and sized along with it.</summary>
    public static void SetContent(IntPtr window, IntPtr view)
    {
        var controller = NSObject.New(ControllerClass);
        NSObject.Send(controller, SetViewSelector, view);
        NSObject.Send(window, SetRootSelector, controller);
        NSObject.Release(controller);
    }

    /// <summary>The UIViewController behind the content of <see cref="SetContent"/>, owned by the window.</summary>
    public static IntPtr ControllerOf(IntPtr window) => NSObject.Send(window, RootSelector);

    /// <summary>Keeps the window over all of a lower level, whichever is shown last: <see cref="AlertLevel"/>, or 0, a
    /// window's own.</summary>
    public static void SetLevel(IntPtr window, double level) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(window, SetLevelSelector, level);

    /// <summary>Hides the window or shows it.</summary>
    public static void SetHidden(IntPtr window, bool hidden) => NSObject.Send(window, SetHiddenSelector, hidden);

    /// <summary>Shows the window over the others of its level and gives it the keyboard.</summary>
    public static void MakeKeyAndVisible(IntPtr window) => NSObject.Send(window, MakeKeyAndVisibleSelector);

    /// <summary>Gives a window that is shown the keyboard, and leaves it under those over it.</summary>
    public static void MakeKey(IntPtr window) => NSObject.Send(window, MakeKeySelector);

    /// <summary>Whether the window has the keyboard.</summary>
    public static bool IsKey(IntPtr window) => NSObject.SendForBoolean(window, IsKeySelector);
}
