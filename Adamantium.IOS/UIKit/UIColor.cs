using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A color.</summary>
public static unsafe class UIColor
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIColor");
    private static readonly IntPtr ColorSelector = ObjCRuntime.RegisterSelector("colorWithRed:green:blue:alpha:");

    /// <summary>A color of parts from 0 to 1, autoreleased.</summary>
    public static IntPtr Create(double red, double green, double blue, double alpha) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, double, double, double, IntPtr>)ObjCRuntime.MessageSend)(Class,
            ColorSelector, red, green, blue, alpha);
}
