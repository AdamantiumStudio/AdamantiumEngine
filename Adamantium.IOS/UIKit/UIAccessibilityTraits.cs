using System;

namespace Adamantium.IOS.UIKit;

/// <summary>What an element is and can do, as VoiceOver tells it.</summary>
[Flags]
public enum UIAccessibilityTraits : ulong
{
    None = 0,
    Button = 1,
    Link = 1 << 1,
    Image = 1 << 2,
    Selected = 1 << 3,
    StaticText = 1 << 6,
    NotEnabled = 1 << 8,

    /// <summary>It changes too often to be told of each time.</summary>
    UpdatesFrequently = 1 << 9,

    /// <summary>A flick up or down changes its value
    /// (<see cref="UIAccessibilityElement.IncrementMethod"/>).</summary>
    Adjustable = 1 << 12,

    /// <summary>Of a container: what is in it are tabs.</summary>
    TabBar = 1 << 15,

    Header = 1 << 16,

    /// <summary>It is on or off: its value is "1" or "0".</summary>
    ToggleButton = 1UL << 53
}
