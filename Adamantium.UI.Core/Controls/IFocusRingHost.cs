namespace Adamantium.UI.Core.Controls;

/// <summary>A window that draws the ring round the element the keyboard is on, above any clipping.</summary>
public interface IFocusRingHost
{
    /// <summary>Draws the ring round <paramref name="element"/>; none for null.</summary>
    void ShowFocusRing(UIComponent element);
}
