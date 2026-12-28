using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>One of the things a drag carries.</summary>
public static unsafe class UIDragItem
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIDragItem");
    private static readonly IntPtr InitSelector = ObjCRuntime.RegisterSelector("initWithItemProvider:");
    private static readonly IntPtr ProviderSelector = ObjCRuntime.RegisterSelector("itemProvider");

    /// <summary>An item of <paramref name="provider"/> (<see cref="NSItemProvider"/>), which it retains; autoreleased.
    /// </summary>
    public static IntPtr Create(IntPtr provider) => NSObject.Autorelease(
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(Class),
            InitSelector, provider));

    /// <summary>What the item is (<see cref="NSItemProvider"/>), owned by it.</summary>
    public static IntPtr ProviderOf(IntPtr item) => NSObject.Send(item, ProviderSelector);
}
