using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>How a dragged item looks, and where it is lifted from.</summary>
public static unsafe class UITargetedDragPreview
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UITargetedDragPreview");
    private static readonly IntPtr TargetClass = UIKitFramework.GetClass("UIDragPreviewTarget");
    private static readonly IntPtr ParametersClass = UIKitFramework.GetClass("UIDragPreviewParameters");
    private static readonly IntPtr InitSelector = ObjCRuntime.RegisterSelector("initWithView:parameters:target:");
    private static readonly IntPtr InitTargetSelector = ObjCRuntime.RegisterSelector("initWithContainer:center:");

    /// <summary>The look of <paramref name="view"/>, in no window yet, lifted from <paramref name="center"/> of
    /// <paramref name="container"/>, which is in one; autoreleased.</summary>
    public static IntPtr Create(IntPtr view, IntPtr container, CGPoint center)
    {
        var target = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGPoint, IntPtr>)ObjCRuntime.MessageSend)(
            NSObject.Alloc(TargetClass), InitTargetSelector, container, center);
        var parameters = NSObject.New(ParametersClass);
        var preview = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(
            NSObject.Alloc(Class), InitSelector, view, parameters, target);
        NSObject.Release(parameters);
        NSObject.Release(target);
        return NSObject.Autorelease(preview);
    }
}
