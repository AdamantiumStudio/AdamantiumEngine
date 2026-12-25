using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Finds two fingers turning.</summary>
public static unsafe class UIRotationGestureRecognizer
{
    private static readonly IntPtr RotationSelector = ObjCRuntime.RegisterSelector("rotation");
    private static readonly IntPtr SetRotationSelector = ObjCRuntime.RegisterSelector("setRotation:");

    /// <summary>The class to make one of (<see cref="UIGestureRecognizer.Create"/>).</summary>
    public static IntPtr Class { get; } = UIKitFramework.GetClass("UIRotationGestureRecognizer");

    /// <summary>How far the fingers turned since this was last asked, in radians clockwise.</summary>
    public static double TakeRotation(IntPtr recognizer)
    {
        var rotation = NSObject.SendForDouble(recognizer, RotationSelector);
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(recognizer, SetRotationSelector,
            0);
        return rotation;
    }
}
