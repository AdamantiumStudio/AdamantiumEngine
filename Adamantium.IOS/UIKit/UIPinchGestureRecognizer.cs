using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Finds a pinch.</summary>
public static unsafe class UIPinchGestureRecognizer
{
    private static readonly IntPtr ScaleSelector = ObjCRuntime.RegisterSelector("scale");
    private static readonly IntPtr SetScaleSelector = ObjCRuntime.RegisterSelector("setScale:");

    /// <summary>The class to make one of (<see cref="UIGestureRecognizer.Create"/>).</summary>
    public static IntPtr Class { get; } = UIKitFramework.GetClass("UIPinchGestureRecognizer");

    /// <summary>How much the fingers spread since this was last asked: above 1 apart, below 1 together.</summary>
    public static double TakeScale(IntPtr recognizer)
    {
        var scale = NSObject.SendForDouble(recognizer, ScaleSelector);
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(recognizer, SetScaleSelector, 1);
        return scale;
    }
}
