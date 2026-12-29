using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Finds two fingers turning.</summary>
public static class UIRotationGestureRecognizer
{
    private static readonly IntPtr RotationSelector = ObjCRuntime.RegisterSelector("rotation");

    /// <summary>The class to make one of (<see cref="UIGestureRecognizer.Create"/>).</summary>
    public static IntPtr Class { get; } = UIKitFramework.GetClass("UIRotationGestureRecognizer");

    /// <summary>How far the fingers turned since they began to, in radians clockwise.</summary>
    public static double RotationOf(IntPtr recognizer) => NSObject.SendForDouble(recognizer, RotationSelector);
}
