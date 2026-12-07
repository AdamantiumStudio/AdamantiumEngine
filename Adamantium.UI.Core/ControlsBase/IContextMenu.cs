using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls;

/// <summary>A right-click flyout, as an element's <see cref="InputUIComponent.ContextMenu"/> sees it: opened at a point
/// or from the keyboard, its rows and the moment it is about to open.</summary>
public interface IContextMenu : IUIComponent
{
    /// <summary>Its rows.</summary>
    IList<object> Items { get; }

    /// <summary>Raised as the menu is about to open, before it is shown.</summary>
    event EventHandler<ContextMenuOpeningEventArgs> Opening;

    /// <summary>Whether it is shown; set false, it closes.</summary>
    bool IsOpen { get; set; }

    /// <summary>Where it stands against the element it opens at.</summary>
    PlacementMode Placement { get; set; }

    /// <summary>How far it is moved across from where <see cref="Placement"/> puts it.</summary>
    double HorizontalOffset { get; set; }

    /// <summary>How far it is moved down from where <see cref="Placement"/> puts it.</summary>
    double VerticalOffset { get; set; }

    /// <summary>Opens the menu against <paramref name="target"/>, by its <see cref="Placement"/>.</summary>
    void Open(UIComponent target);

    /// <summary>Opens the menu at <paramref name="point"/>, in <paramref name="target"/>'s own space.</summary>
    void Open(UIComponent target, Vector2<double> point);

    /// <summary>Opens the menu at a place the keyboard chose, <paramref name="point"/> in <paramref name="target"/>'s own
    /// space: not one anybody pointed at.</summary>
    void OpenFromKeyboard(UIComponent target, Vector2<double> point);

    /// <summary>Puts the keyboard on the menu's first row once its rows are built.</summary>
    void MoveKeyboardInsideWhenReady();
}
