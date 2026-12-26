using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A shape the pointer of a mouse or a trackpad takes.</summary>
public static unsafe class UIPointerShape
{
    private const nuint HorizontalAxis = 1;
    private const nuint VerticalAxis = 2;

    private static readonly IntPtr Class = UIKitFramework.GetClass("UIPointerShape");
    private static readonly IntPtr BeamSelector = ObjCRuntime.RegisterSelector("beamWithPreferredLength:axis:");
    private static readonly IntPtr RoundedSelector = ObjCRuntime.RegisterSelector("shapeWithRoundedRect:cornerRadius:");
    private static readonly IntPtr PathSelector = ObjCRuntime.RegisterSelector("shapeWithPath:");

    /// <summary>A line <paramref name="length"/> points long, as over text; autoreleased.</summary>
    public static IntPtr CreateBeam(double length, bool isVertical) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, nuint, IntPtr>)ObjCRuntime.MessageSend)(Class, BeamSelector,
            length, isVertical ? VerticalAxis : HorizontalAxis);

    /// <summary>A rectangle with round corners around where the pointer is, moved off it by the rectangle's origin;
    /// autoreleased.</summary>
    public static IntPtr CreateRounded(CGRect rectangle, double cornerRadius) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGRect, double, IntPtr>)ObjCRuntime.MessageSend)(Class, RoundedSelector,
            rectangle, cornerRadius);

    /// <summary>The outline <paramref name="path"/> (<see cref="UIBezierPath"/>), the top left corner of its bounds
    /// where the pointer is; autoreleased.</summary>
    public static IntPtr Create(IntPtr path) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(Class, PathSelector, path);
}
