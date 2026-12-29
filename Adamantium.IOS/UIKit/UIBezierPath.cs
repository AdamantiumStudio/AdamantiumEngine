using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>An outline of lines and arcs, its figures filled where they wind one way more than the other.</summary>
public static unsafe class UIBezierPath
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIBezierPath");
    private static readonly IntPtr CreateSelector = ObjCRuntime.RegisterSelector("bezierPath");
    private static readonly IntPtr MoveToSelector = ObjCRuntime.RegisterSelector("moveToPoint:");
    private static readonly IntPtr AddLineSelector = ObjCRuntime.RegisterSelector("addLineToPoint:");
    private static readonly IntPtr AddArcSelector =
        ObjCRuntime.RegisterSelector("addArcWithCenter:radius:startAngle:endAngle:clockwise:");
    private static readonly IntPtr CloseSelector = ObjCRuntime.RegisterSelector("closePath");

    /// <summary>An empty outline, autoreleased.</summary>
    public static IntPtr Create() => NSObject.Send(Class, CreateSelector);

    /// <summary>Begins another figure at <paramref name="point"/>.</summary>
    public static void MoveTo(IntPtr path, CGPoint point) => Send(path, MoveToSelector, point);

    /// <summary>Goes straight on to <paramref name="point"/>.</summary>
    public static void AddLine(IntPtr path, CGPoint point) => Send(path, AddLineSelector, point);

    /// <summary>Goes on around <paramref name="center"/> from one angle to another, in radians clockwise from its
    /// right; straight to where the arc begins first.</summary>
    public static void AddArc(IntPtr path, CGPoint center, double radius, double startAngle, double endAngle,
        bool isClockwise) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGPoint, double, double, double, byte, void>)ObjCRuntime.MessageSend)(
            path, AddArcSelector, center, radius, startAngle, endAngle, isClockwise ? (byte)1 : (byte)0);

    /// <summary>Ends the figure where it began.</summary>
    public static void Close(IntPtr path) => NSObject.Send(path, CloseSelector);

    private static void Send(IntPtr path, IntPtr selector, CGPoint point) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGPoint, void>)ObjCRuntime.MessageSend)(path, selector, point);
}
