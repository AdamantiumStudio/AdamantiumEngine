using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>An animation of the system's own as something is dragged (<see cref="UIDragInteraction.LiftMethod"/>).
/// </summary>
public static unsafe class UIDragAnimating
{
    private static readonly IntPtr AddCompletionSelector = ObjCRuntime.RegisterSelector("addCompletion:");

    /// <summary>Has <paramref name="onCompleted"/>, a block, told where the animation ended, a
    /// <see cref="UIViewAnimatingPosition"/>.</summary>
    public static void AddCompletion(IntPtr animator, IntPtr onCompleted) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(animator, AddCompletionSelector,
            onCompleted);
}
