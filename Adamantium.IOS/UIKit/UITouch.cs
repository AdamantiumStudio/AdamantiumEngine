using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A finger or a pencil on the display: the same object from when it comes down until it is lifted.</summary>
public static unsafe class UITouch
{
    private static readonly IntPtr LocationSelector = ObjCRuntime.RegisterSelector("preciseLocationInView:");
    private static readonly IntPtr TypeSelector = ObjCRuntime.RegisterSelector("type");
    private static readonly IntPtr TimestampSelector = ObjCRuntime.RegisterSelector("timestamp");
    private static readonly IntPtr ForceSelector = ObjCRuntime.RegisterSelector("force");
    private static readonly IntPtr MaximumForceSelector = ObjCRuntime.RegisterSelector("maximumPossibleForce");
    private static readonly IntPtr RadiusSelector = ObjCRuntime.RegisterSelector("majorRadius");
    private static readonly IntPtr AltitudeSelector = ObjCRuntime.RegisterSelector("altitudeAngle");
    private static readonly IntPtr AzimuthSelector = ObjCRuntime.RegisterSelector("azimuthAngleInView:");
    private static readonly IntPtr RollSelector = ObjCRuntime.RegisterSelector("rollAngle");

    /// <summary>Where it is on <paramref name="view"/>, as precisely as the display tells.</summary>
    public static CGPoint LocationIn(IntPtr touch, IntPtr view) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGPoint>)ObjCRuntime.MessageSend)(touch, LocationSelector, view);

    /// <summary>What touches.</summary>
    public static UITouchType TypeOf(IntPtr touch) => (UITouchType)NSObject.SendForInteger(touch, TypeSelector);

    /// <summary>When it came to be as it is, in seconds since the system started.</summary>
    public static double TimestampOf(IntPtr touch) => NSObject.SendForDouble(touch, TimestampSelector);

    /// <summary>How hard it presses, 1 for an average touch; 0 where the display does not tell.</summary>
    public static double ForceOf(IntPtr touch) => NSObject.SendForDouble(touch, ForceSelector);

    /// <summary>The hardest it can press; 0 where the display does not tell.</summary>
    public static double MaximumForceOf(IntPtr touch) => NSObject.SendForDouble(touch, MaximumForceSelector);

    /// <summary>The radius of where it touches, in points.</summary>
    public static double RadiusOf(IntPtr touch) => NSObject.SendForDouble(touch, RadiusSelector);

    /// <summary>The angle between a pencil and the display, in radians: a quarter of a turn upright.</summary>
    public static double AltitudeOf(IntPtr touch) => NSObject.SendForDouble(touch, AltitudeSelector);

    /// <summary>Where a pencil leans to on <paramref name="view"/>, in radians clockwise from its right.</summary>
    public static double AzimuthIn(IntPtr touch, IntPtr view) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, double>)ObjCRuntime.MessageSend)(touch, AzimuthSelector, view);

    /// <summary>How far a pencil is turned about itself, in radians; 0 for one that does not tell.</summary>
    public static double RollOf(IntPtr touch) => NSObject.SendForDouble(touch, RollSelector);
}
