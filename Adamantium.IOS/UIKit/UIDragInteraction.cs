using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Has the user drag things out of a view (<see cref="UIView.AddInteraction"/>): held by a finger, or moved
/// with the button of a mouse down. UIKit begins the drag, never the application.</summary>
public static unsafe class UIDragInteraction
{
    /// <summary>The protocol its delegate conforms to.</summary>
    public const string DelegateProtocol = "UIDragInteractionDelegate";

    /// <summary>The method that answers with an NSArray of <see cref="UIDragItem"/>s what is dragged from where the
    /// <see cref="UIDragDropSession"/> is; none for nothing.</summary>
    public const string ItemsMethod = "dragInteraction:itemsForBeginningSession:";

    /// <summary>The method that answers with a <see cref="UITargetedDragPreview"/> how an item looks as it is lifted;
    /// null for one not seen.</summary>
    public const string PreviewMethod = "dragInteraction:previewForLiftingItem:session:";

    /// <summary>The method told that items are being lifted, by an animation (<see cref="UIDragAnimating"/>) that goes
    /// back to its start if the user lets go meanwhile.</summary>
    public const string LiftMethod = "dragInteraction:willAnimateLiftWithAnimator:session:";

    /// <summary>The method told that the user carries the lifted items off.</summary>
    public const string BegunMethod = "dragInteraction:sessionWillBegin:";

    /// <summary>The method that answers whether the drag may move what it carries, within the application.</summary>
    public const string AllowsMoveMethod = "dragInteraction:sessionAllowsMoveOperation:";

    /// <summary>The method told that a drag that had begun has ended, and with which <see cref="UIDropOperation"/>.
    /// </summary>
    public const string EndedMethod = "dragInteraction:session:didEndWithOperation:";

    private static readonly IntPtr Class = UIKitFramework.GetClass("UIDragInteraction");
    private static readonly IntPtr InitSelector = ObjCRuntime.RegisterSelector("initWithDelegate:");
    private static readonly IntPtr SetEnabledSelector = ObjCRuntime.RegisterSelector("setEnabled:");

    /// <summary>An interaction, owned by the caller, that asks and tells <paramref name="asked"/>, which it does not
    /// retain. It is enabled on every device: UIKit's own is off on an iPhone.</summary>
    public static IntPtr Create(IntPtr asked)
    {
        var interaction = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(
            NSObject.Alloc(Class), InitSelector, asked);
        NSObject.Send(interaction, SetEnabledSelector, true);
        return interaction;
    }
}
