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
    private static readonly IntPtr SetShadowOffsetSelector = ObjCRuntime.RegisterSelector("setShadowOffset:");
    private static readonly IntPtr SetShadowRadiusSelector = ObjCRuntime.RegisterSelector("setShadowRadius:");
    private static readonly IntPtr SetShadowOpacitySelector = ObjCRuntime.RegisterSelector("setShadowOpacity:");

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

    /// <summary>Has the layer throw a black shadow <paramref name="drop"/> points down, blurred over
    /// <paramref name="radius"/> points and <paramref name="opacity"/> strong, from 0 to 1.</summary>
    public static void SetShadow(IntPtr layer, double drop, double radius, float opacity)
    {
        ((delegate* unmanaged<IntPtr, IntPtr, CGSize, void>)ObjCRuntime.MessageSend)(layer, SetShadowOffsetSelector,
            new CGSize(0, drop));
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(layer, SetShadowRadiusSelector,
            radius);
        ((delegate* unmanaged<IntPtr, IntPtr, float, void>)ObjCRuntime.MessageSend)(layer, SetShadowOpacitySelector,
            opacity);
    }

    /// <summary>Sets the layer's own rectangle, in points. A view that hosts a layer sets it.</summary>
    public static void SetBounds(IntPtr layer, CGRect bounds) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGRect, void>)ObjCRuntime.MessageSend)(layer, SetBoundsSelector, bounds);
}
