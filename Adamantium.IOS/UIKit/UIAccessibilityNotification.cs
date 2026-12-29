namespace Adamantium.IOS.UIKit;

/// <summary>What an application tells the assistive technologies of, by <see cref="UIAccessibility"/>.</summary>
public enum UIAccessibilityNotification : uint
{
    /// <summary>Another screen, a dialog or a menu came: the reader goes to the element told with it, else to the
    /// first.</summary>
    ScreenChanged = 1000,

    /// <summary>Some elements came or went: the reader goes to the element told with it, else stays.</summary>
    LayoutChanged = 1001,

    /// <summary>What is scrolled stands elsewhere now; the string told with it says where.</summary>
    PageScrolled = 1009
}
