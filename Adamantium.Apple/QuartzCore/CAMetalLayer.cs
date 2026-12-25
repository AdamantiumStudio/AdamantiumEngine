using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.QuartzCore;

/// <summary>The layer Metal draws into, and Vulkan on Apple's platforms (VK_EXT_metal_surface): its drawable size is in
/// device pixels, its contents scale the pixels per point.</summary>
public static unsafe class CAMetalLayer
{
    private static readonly IntPtr Class = ObjCFrameworks.GetClass("CAMetalLayer");
    private static readonly IntPtr LayerSelector = ObjCRuntime.RegisterSelector("layer");
    private static readonly IntPtr SetContentsScaleSelector = ObjCRuntime.RegisterSelector("setContentsScale:");
    private static readonly IntPtr SetDrawableSizeSelector = ObjCRuntime.RegisterSelector("setDrawableSize:");

    /// <summary>A new CAMetalLayer, autoreleased: a view that hosts it keeps it.</summary>
    public static IntPtr Create() => NSObject.Send(Class, LayerSelector);

    private static readonly IntPtr SetOpaqueSelector = ObjCRuntime.RegisterSelector("setOpaque:");

    /// <summary>Sets whether the layer hides what is below it, whatever the alpha drawn.</summary>
    public static void SetOpaque(IntPtr layer, bool opaque) => NSObject.Send(layer, SetOpaqueSelector, opaque);

    /// <summary>Sets the pixels per point the layer draws at.</summary>
    public static void SetContentsScale(IntPtr layer, double scale) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(layer, SetContentsScaleSelector, scale);

    /// <summary>Sets the size of the layer's drawables, in device pixels.</summary>
    public static void SetDrawableSize(IntPtr layer, CGSize size) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGSize, void>)ObjCRuntime.MessageSend)(layer, SetDrawableSizeSelector, size);
}
