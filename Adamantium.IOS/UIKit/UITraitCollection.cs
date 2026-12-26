using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What the system tells a view or a scene of where it is shown.</summary>
public static unsafe class UITraitCollection
{
    private const nint Dark = 2;
    private const nint Active = 1;

    private static readonly IntPtr StyleTrait = UIKitFramework.GetClass("UITraitUserInterfaceStyle");
    private static readonly IntPtr ActiveTrait = UIKitFramework.GetClass("UITraitActiveAppearance");
    private static readonly IntPtr ActiveSelector = ObjCRuntime.RegisterSelector("activeAppearance");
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
        Follow(viewOrScene, StyleTrait, target, selector);

    /// <summary>Whether <paramref name="viewOrScene"/> is the one the user works in, of all there are side by side: the
    /// keys pressed are for it.</summary>
    public static bool IsActive(IntPtr viewOrScene) =>
        NSObject.SendForInteger(NSObject.Send(viewOrScene, TraitsSelector), ActiveSelector) == Active;

    /// <summary>Sends <paramref name="selector"/> to <paramref name="target"/>, which is not retained, every time what
    /// <see cref="IsActive"/> tells of <paramref name="viewOrScene"/> changes.</summary>
    public static void FollowActive(IntPtr viewOrScene, IntPtr target, string selector) =>
        Follow(viewOrScene, ActiveTrait, target, selector);

    private static void Follow(IntPtr viewOrScene, IntPtr trait, IntPtr target, string selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(viewOrScene,
            RegisterSelector, NSArray.Create([trait]), target, ObjCRuntime.RegisterSelector(selector));
}
