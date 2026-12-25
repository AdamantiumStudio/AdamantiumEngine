using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.QuartzCore;

/// <summary>What a Core Animation layer shows.</summary>
public static unsafe class CALayer
{
    private static readonly IntPtr SetContentsSelector = ObjCRuntime.RegisterSelector("setContents:");
    private static readonly IntPtr SetContentsScaleSelector = ObjCRuntime.RegisterSelector("setContentsScale:");
    private static readonly IntPtr SetBoundsSelector = ObjCRuntime.RegisterSelector("setBounds:");

    /// <summary>Shows <paramref name="image"/> (a CGImage, which the layer retains) stretched over the layer.</summary>
    public static void SetContents(IntPtr layer, IntPtr image) => NSObject.Send(layer, SetContentsSelector, image);

    /// <summary>Sets the pixels per point of the layer's contents.</summary>
    public static void SetContentsScale(IntPtr layer, double scale) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(layer, SetContentsScaleSelector, scale);

    private static readonly IntPtr SetContentsGravitySelector = ObjCRuntime.RegisterSelector("setContentsGravity:");

    // The value of kCAGravityTopLeft.
    private static readonly IntPtr TopLeft = NSString.Create("topLeft");

    /// <summary>Has contents of another size than the layer stay as they are in its top left corner, not stretched.
    /// </summary>
    public static void PinContentsToTopLeft(IntPtr layer) => NSObject.Send(layer, SetContentsGravitySelector, TopLeft);

    /// <summary>Sets the layer's own rectangle, in points. A view that hosts a layer sets it.</summary>
    public static void SetBounds(IntPtr layer, CGRect bounds) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGRect, void>)ObjCRuntime.MessageSend)(layer, SetBoundsSelector, bounds);
}
