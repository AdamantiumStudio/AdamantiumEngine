using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Base;

/// <summary>A control that owns items and shows them in containers, as the presenter in a container sees it: what is
/// its own goes back to it, not away.</summary>
internal interface IItemsOwner
{
    /// <summary>Whether <paramref name="item"/> is one of its items.</summary>
    bool HasItem(object item);

    /// <summary>Whether it holds <paramref name="content"/> - an item, or the content of one - so it can come back.</summary>
    bool HoldsContent(object content);

    /// <summary>Takes <paramref name="item"/>, one of its own, as it is first shown.</summary>
    void HoldShownItem(IUIComponent item);
}
