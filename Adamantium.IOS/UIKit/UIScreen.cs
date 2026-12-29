using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A display.</summary>
public static class UIScreen
{
    private static readonly IntPtr NativeScaleSelector = ObjCRuntime.RegisterSelector("nativeScale");
    private static readonly IntPtr MaximumFramesSelector = ObjCRuntime.RegisterSelector("maximumFramesPerSecond");

    /// <summary>The device pixels per point.</summary>
    public static double NativeScaleOf(IntPtr screen) => NSObject.SendForDouble(screen, NativeScaleSelector);

    /// <summary>The most frames a second the display shows.</summary>
    public static double MaximumFramesPerSecondOf(IntPtr screen) =>
        NSObject.SendForInteger(screen, MaximumFramesSelector);
}
