using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Has a view take what is dropped on it (<see cref="UIView.AddInteraction"/>).</summary>
public static unsafe class UIDropInteraction
{
    /// <summary>The protocol its delegate conforms to.</summary>
    public const string DelegateProtocol = "UIDropInteractionDelegate";

    /// <summary>The method that answers with <see cref="CreateProposal"/> what a drag over the view
    /// (<see cref="UIDragDropSession"/>) would do where it is.</summary>
    public const string UpdatedMethod = "dropInteraction:sessionDidUpdate:";

    /// <summary>The method told that the drag left the view.</summary>
    public const string ExitedMethod = "dropInteraction:sessionDidExit:";

    /// <summary>The method told of the drop: what is carried can be asked for within it only.</summary>
    public const string DroppedMethod = "dropInteraction:performDrop:";

    /// <summary>The method told that a drag that was over the view has ended, wherever it did.</summary>
    public const string EndedMethod = "dropInteraction:sessionDidEnd:";

    private static readonly IntPtr Class = UIKitFramework.GetClass("UIDropInteraction");
    private static readonly IntPtr ProposalClass = UIKitFramework.GetClass("UIDropProposal");
    private static readonly IntPtr InitSelector = ObjCRuntime.RegisterSelector("initWithDelegate:");
    private static readonly IntPtr InitProposalSelector = ObjCRuntime.RegisterSelector("initWithDropOperation:");

    /// <summary>An interaction, owned by the caller, that tells <paramref name="told"/>, which it does not retain.
    /// </summary>
    public static IntPtr Create(IntPtr told) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(Class),
            InitSelector, told);

    /// <summary>That a drop would do <paramref name="operation"/> (UIDropProposal), autoreleased.</summary>
    public static IntPtr CreateProposal(UIDropOperation operation) => NSObject.Autorelease(
        ((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(ProposalClass),
            InitProposalSelector, (nint)operation));
}
