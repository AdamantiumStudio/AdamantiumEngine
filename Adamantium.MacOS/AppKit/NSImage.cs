using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.MacOS.AppKit;

/// <summary>AppKit images, made from Core Graphics ones.</summary>
public static unsafe class NSImage
{
    private static readonly IntPtr Class = AppKitFramework.GetClass("NSImage");
    private static readonly IntPtr InitWithCGImageSelector = ObjCRuntime.RegisterSelector("initWithCGImage:size:");

    private static readonly IntPtr CopySelector = ObjCRuntime.RegisterSelector("copy");
    private static readonly IntPtr SetSizeSelector = ObjCRuntime.RegisterSelector("setSize:");

    /// <summary>A copy of <paramref name="image"/> at <paramref name="size"/> points, owned by the caller.</summary>
    public static IntPtr Copy(IntPtr image, CGSize size)
    {
        var copy = NSObject.Send(image, CopySelector);
        ((delegate* unmanaged<IntPtr, IntPtr, CGSize, void>)ObjCRuntime.MessageSend)(copy, SetSizeSelector, size);
        return copy;
    }

    /// <summary>A new NSImage of <paramref name="cgImage"/> at <paramref name="size"/> points, owned by the caller.
    /// </summary>
    public static IntPtr FromCGImage(IntPtr cgImage, CGSize size) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGSize, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(Class),
            InitWithCGImageSelector, cgImage, size);
}
