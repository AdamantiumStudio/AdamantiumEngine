using Adamantium.UI.Core;

namespace Adamantium.UI.Core.Controls;

/// <summary>An element that scrolls what it holds, as an element inside it sees it: it can be asked to scroll it into
/// view.</summary>
public interface IScrollViewer
{
    /// <summary>Scrolls the least needed to make <paramref name="target"/>, an element inside it, visible.</summary>
    void BringDescendantIntoView(IUIComponent target);
}
