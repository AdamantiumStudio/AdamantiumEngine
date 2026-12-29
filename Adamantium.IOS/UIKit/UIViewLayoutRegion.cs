using System;
using System.Runtime.Versioning;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A part of a view that is free of what the system lays over it.</summary>
[SupportedOSPlatform("ios26.0")]
public static unsafe class UIViewLayoutRegion
{
    private const nuint Horizontal = 1;
    private const nuint Vertical = 2;

    private static readonly IntPtr Class = UIKitFramework.GetClass("UIViewLayoutRegion");
    private static readonly IntPtr SafeAreaSelector =
        ObjCRuntime.RegisterSelector("safeAreaLayoutRegionWithCornerAdaptation:");

    /// <summary>The safe area, narrower by the system's buttons in the window's corner; autoreleased.</summary>
    public static IntPtr CreateBesideCorners() => Create(Horizontal);

    /// <summary>The safe area, lower by the system's buttons in the window's corner; autoreleased.</summary>
    public static IntPtr CreateBelowCorners() => Create(Vertical);

    private static IntPtr Create(nuint axis) =>
        ((delegate* unmanaged<IntPtr, IntPtr, nuint, IntPtr>)ObjCRuntime.MessageSend)(Class, SafeAreaSelector, axis);
}
