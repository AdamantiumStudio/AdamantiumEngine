using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Has a view decide how the pointer looks over it (<see cref="UIView.AddInteraction"/>).</summary>
public static unsafe class UIPointerInteraction
{
    /// <summary>The method its delegate answers a <see cref="UIPointerStyle"/> from.</summary>
    public const string StyleMethod = "pointerInteraction:styleForRegion:";

    private static readonly IntPtr Class = UIKitFramework.GetClass("UIPointerInteraction");
    private static readonly IntPtr InitSelector = ObjCRuntime.RegisterSelector("initWithDelegate:");
    private static readonly IntPtr InvalidateSelector = ObjCRuntime.RegisterSelector("invalidate");

    /// <summary>An interaction, owned by the caller, that asks <paramref name="asked"/>, which it does not retain.
    /// </summary>
    public static IntPtr Create(IntPtr asked) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(Class),
            InitSelector, asked);

    /// <summary>Has it ask again, though the pointer stays where it is.</summary>
    public static void Invalidate(IntPtr interaction) => NSObject.Send(interaction, InvalidateSelector);
}
