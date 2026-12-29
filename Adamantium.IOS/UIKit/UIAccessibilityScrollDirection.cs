namespace Adamantium.IOS.UIKit;

/// <summary>Where the reader scrolls: up and down as the scroll bar goes, left and right as the fingers do.</summary>
public enum UIAccessibilityScrollDirection
{
    /// <summary>Back to what is on the left.</summary>
    Right = 1,

    /// <summary>On to what is on the right.</summary>
    Left,

    Up,
    Down,
    Next,
    Previous
}
