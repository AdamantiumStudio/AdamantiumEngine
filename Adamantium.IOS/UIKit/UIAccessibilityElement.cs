using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>An element of what a view draws, for the assistive technologies: a class under it answers what it is by the
/// methods of the protocol UIAccessibility.</summary>
public static unsafe class UIAccessibilityElement
{
    /// <summary>A flick up on an <see cref="UIAccessibilityTraits.Adjustable"/> element.</summary>
    public const string IncrementMethod = "accessibilityIncrement";

    /// <summary>What a table (<see cref="UIAccessibilityContainerType.DataTable"/>) conforms to.</summary>
    public const string TableProtocol = "UIAccessibilityContainerDataTable";

    /// <summary>What a cell of a table conforms to.</summary>
    public const string CellProtocol = "UIAccessibilityContainerDataTableCell";

    private static readonly IntPtr InitSelector = ObjCRuntime.RegisterSelector("initWithAccessibilityContainer:");

    /// <summary>Starts a class of elements.</summary>
    public static ObjCClassBuilder BuildClass(string name)
    {
        UIKitFramework.GetClass(nameof(UIAccessibilityElement));
        return new ObjCClassBuilder(name, nameof(UIAccessibilityElement));
    }

    /// <summary>An element of <paramref name="elementClass"/> in <paramref name="container"/>, a view or another
    /// element, which it does not retain; owned by the caller.</summary>
    public static IntPtr Create(IntPtr elementClass, IntPtr container) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(elementClass),
            InitSelector, container);
}
