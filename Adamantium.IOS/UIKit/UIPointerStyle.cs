using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>How the pointer of a mouse or a trackpad looks over a part of a view.</summary>
public static unsafe class UIPointerStyle
{
    private const nuint NoAxis = 0;

    private static readonly IntPtr Class = UIKitFramework.GetClass("UIPointerStyle");
    private static readonly IntPtr SystemSelector = ObjCRuntime.RegisterSelector("systemPointerStyle");
    private static readonly IntPtr HiddenSelector = ObjCRuntime.RegisterSelector("hiddenPointerStyle");
    private static readonly IntPtr ShapeSelector = ObjCRuntime.RegisterSelector("styleWithShape:constrainedAxes:");
    private static readonly IntPtr SetAccessoriesSelector = ObjCRuntime.RegisterSelector("setAccessories:");

    /// <summary>The system's own pointer; autoreleased.</summary>
    public static IntPtr CreateSystem() => NSObject.Send(Class, SystemSelector);

    /// <summary>No pointer; autoreleased.</summary>
    public static IntPtr CreateHidden() => NSObject.Send(Class, HiddenSelector);

    /// <summary>A pointer of <paramref name="shape"/> (<see cref="UIPointerShape"/>) that goes wherever it is moved;
    /// autoreleased.</summary>
    public static IntPtr Create(IntPtr shape) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, nuint, IntPtr>)ObjCRuntime.MessageSend)(Class, ShapeSelector,
            shape, NoAxis);

    /// <summary>Has <paramref name="accessories"/> (<see cref="UIPointerAccessory"/>) go along with the pointer.
    /// </summary>
    public static void SetAccessories(IntPtr style, params ReadOnlySpan<IntPtr> accessories) =>
        NSObject.Send(style, SetAccessoriesSelector, NSArray.Create(accessories));
}
