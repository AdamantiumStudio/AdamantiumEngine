using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What the system tells a view or a scene of where it is shown.</summary>
public static unsafe class UITraitCollection
{
    private const nint Dark = 2;

    private static readonly IntPtr StyleTrait = UIKitFramework.GetClass("UITraitUserInterfaceStyle");
    private static readonly IntPtr TraitsSelector = ObjCRuntime.RegisterSelector("traitCollection");
    private static readonly IntPtr StyleSelector = ObjCRuntime.RegisterSelector("userInterfaceStyle");
    private static readonly IntPtr RegisterSelector =
        ObjCRuntime.RegisterSelector("registerForTraitChanges:withTarget:action:");

    /// <summary>Whether what is shown on <paramref name="viewOrScene"/> is to be dark.</summary>
    public static bool IsDark(IntPtr viewOrScene) =>
        NSObject.SendForInteger(NSObject.Send(viewOrScene, TraitsSelector), StyleSelector) == Dark;

    /// <summary>Sends <paramref name="selector"/> to <paramref name="target"/>, which is not retained, every time what
    /// <see cref="IsDark"/> tells of <paramref name="viewOrScene"/> changes.</summary>
    public static void FollowDark(IntPtr viewOrScene, IntPtr target, string selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(viewOrScene,
            RegisterSelector, NSArray.Create([StyleTrait]), target, ObjCRuntime.RegisterSelector(selector));
}
