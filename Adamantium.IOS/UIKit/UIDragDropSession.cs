using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>A drag under way, as <see cref="UIDragInteraction"/> and <see cref="UIDropInteraction"/> tell of it.
/// </summary>
public static unsafe class UIDragDropSession
{
    private static readonly IntPtr ItemsSelector = ObjCRuntime.RegisterSelector("items");
    private static readonly IntPtr LocationSelector = ObjCRuntime.RegisterSelector("locationInView:");
    private static readonly IntPtr LocalSelector = ObjCRuntime.RegisterSelector("localDragSession");

    /// <summary>The <see cref="UIDragItem"/>s it carries, an NSArray.</summary>
    public static IntPtr ItemsOf(IntPtr session) => NSObject.Send(session, ItemsSelector);

    /// <summary>Where it is on <paramref name="view"/>.</summary>
    public static CGPoint LocationIn(IntPtr session, IntPtr view) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, CGPoint>)ObjCRuntime.MessageSend)(session, LocationSelector, view);

    /// <summary>The drag of this application that <paramref name="dropSession"/>, one of
    /// <see cref="UIDropInteraction"/>, is of; null for one of another.</summary>
    public static IntPtr LocalDragOf(IntPtr dropSession) => NSObject.Send(dropSession, LocalSelector);
}
