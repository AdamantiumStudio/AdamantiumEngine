using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A small shape that goes along beside the pointer's own.</summary>
public static unsafe class UIPointerAccessory
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIPointerAccessory");
    private static readonly IntPtr CreateSelector = ObjCRuntime.RegisterSelector("accessoryWithShape:position:");
    private static readonly IntPtr ArrowSelector = ObjCRuntime.RegisterSelector("arrowAccessoryWithPosition:");

    /// <summary><paramref name="shape"/> (<see cref="UIPointerShape"/>) at <paramref name="position"/>; autoreleased.
    /// </summary>
    public static IntPtr Create(IntPtr shape, UIPointerAccessoryPosition position) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, UIPointerAccessoryPosition, IntPtr>)ObjCRuntime.MessageSend)(
            Class, CreateSelector, shape, position);

    /// <summary>An arrow at <paramref name="position"/>, pointing away from the pointer; autoreleased.</summary>
    public static IntPtr CreateArrow(UIPointerAccessoryPosition position) =>
        ((delegate* unmanaged<IntPtr, IntPtr, UIPointerAccessoryPosition, IntPtr>)ObjCRuntime.MessageSend)(Class,
            ArrowSelector, position);
}
