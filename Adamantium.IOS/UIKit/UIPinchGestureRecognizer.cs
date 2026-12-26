using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Finds a pinch.</summary>
public static class UIPinchGestureRecognizer
{
    private static readonly IntPtr ScaleSelector = ObjCRuntime.RegisterSelector("scale");

    /// <summary>The class to make one of (<see cref="UIGestureRecognizer.Create"/>).</summary>
    public static IntPtr Class { get; } = UIKitFramework.GetClass("UIPinchGestureRecognizer");

    /// <summary>How much the fingers spread since the pinch began: above 1 apart, below 1 together.</summary>
    public static double ScaleOf(IntPtr recognizer) => NSObject.SendForDouble(recognizer, ScaleSelector);
}
