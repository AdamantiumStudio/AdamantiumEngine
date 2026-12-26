using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Finds a pointer moving over a view with no button held, or a pencil held close above it.</summary>
public static class UIHoverGestureRecognizer
{
    private static readonly IntPtr AltitudeSelector = ObjCRuntime.RegisterSelector("altitudeAngle");
    private static readonly IntPtr AzimuthSelector = ObjCRuntime.RegisterSelector("azimuthAngleInView:");
    private static readonly IntPtr RollSelector = ObjCRuntime.RegisterSelector("rollAngle");

    /// <summary>The class to make one of (<see cref="UIGestureRecognizer.Create"/>).</summary>
    public static IntPtr Class { get; } = UIKitFramework.GetClass("UIHoverGestureRecognizer");

    /// <summary>The angle between a pencil and the display, as <see cref="UITouch.AltitudeOf"/>.</summary>
    public static double AltitudeOf(IntPtr recognizer) => NSObject.SendForDouble(recognizer, AltitudeSelector);

    /// <summary>Where a pencil leans to on <paramref name="view"/>, as <see cref="UITouch.AzimuthIn"/>.</summary>
    public static double AzimuthIn(IntPtr recognizer, IntPtr view) =>
        NSObject.SendForDouble(recognizer, AzimuthSelector, view);

    /// <summary>How far a pencil is turned about itself, as <see cref="UITouch.RollOf"/>.</summary>
    public static double RollOf(IntPtr recognizer) => NSObject.SendForDouble(recognizer, RollSelector);
}
