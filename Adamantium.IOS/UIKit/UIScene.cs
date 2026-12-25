using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A scene: the part of the display, and of the application switcher, that windows of the application are in.
/// Its notifications are about the scene.</summary>
public static class UIScene
{
    /// <summary>A scene is there to put windows in.</summary>
    public const string WillConnectNotification = "UISceneWillConnectNotification";

    /// <summary>UIKit let go of a scene; the user may open another.</summary>
    public const string DidDisconnectNotification = "UISceneDidDisconnectNotification";

    /// <summary>The scene has the user's attention.</summary>
    public const string DidActivateNotification = "UISceneDidActivateNotification";

    /// <summary>The scene loses the user's attention, though it may stay in sight.</summary>
    public const string WillDeactivateNotification = "UISceneWillDeactivateNotification";

    /// <summary>The scene comes into sight.</summary>
    public const string WillEnterForegroundNotification = "UISceneWillEnterForegroundNotification";

    /// <summary>The scene went out of sight: the GPU may not be given work any more.</summary>
    public const string DidEnterBackgroundNotification = "UISceneDidEnterBackgroundNotification";

    private static readonly IntPtr WindowSceneClass = UIKitFramework.GetClass("UIWindowScene");
    private static readonly IntPtr IsKindSelector = ObjCRuntime.RegisterSelector("isKindOfClass:");
    private static readonly IntPtr ScreenSelector = ObjCRuntime.RegisterSelector("screen");
    private static readonly IntPtr SetTitleSelector = ObjCRuntime.RegisterSelector("setTitle:");

    /// <summary>Whether windows can be put in the scene (UIWindowScene).</summary>
    public static bool TakesWindows(IntPtr scene) =>
        NSObject.SendForBoolean(scene, IsKindSelector, WindowSceneClass);

    /// <summary>The display the scene is on.</summary>
    public static IntPtr ScreenOf(IntPtr scene) => NSObject.Send(scene, ScreenSelector);

    /// <summary>Names the scene in the application switcher.</summary>
    public static void SetTitle(IntPtr scene, string title)
    {
        var text = NSString.Create(title);
        NSObject.Send(scene, SetTitleSelector, text);
        NSObject.Release(text);
    }
}
