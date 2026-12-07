namespace Adamantium.UI.Core.Controls;

/// <summary>
/// Where a popup positions its child relative to its placement target. The popup
/// re-evaluates this every frame, so it follows a moving target (e.g. a tooltip riding a slider thumb).
/// </summary>
public enum PlacementMode
{
    /// <summary>Below the target, lined up by the popup's placement alignment.</summary>
    Bottom,

    /// <summary>Above the target, lined up by the popup's placement alignment.</summary>
    Top,

    /// <summary>To the left of the target, lined up by the popup's placement alignment.</summary>
    Left,

    /// <summary>To the right of the target, lined up by the popup's placement alignment.</summary>
    Right,

    /// <summary>Centered over the target.</summary>
    Center,

    /// <summary>At the target's top-left corner (then offset) - the "exact position" mode.</summary>
    Relative,

    /// <summary>A tooltip's card just under the point the pointer rested on over its element - for a wide element, a list
    /// row, whose edge is far from the pointer. A popup itself has no pointer to go by: placed so, it stands as
    /// <see cref="Relative"/> does.</summary>
    Pointer
}
