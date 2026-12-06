using Adamantium.Mathematics;

namespace Adamantium.UI3D;

/// <summary>How the controls in a scene look: their text, colors and sizes, in points of the screen - pixels at 100%.
/// One style is shared by the controls given it, so a change of it shows on them all.</summary>
public sealed class Style
{
    /// <summary>What a control with no style of its own is drawn with.</summary>
    public static Style Default { get; } = new();

    /// <summary>The family of the text's font; null or empty for the system's interface font.</summary>
    public string FontFamily { get; set; }

    /// <summary>How big the text is, in points.</summary>
    public float FontSize { get; set; } = 14;

    /// <summary>The color of the text.</summary>
    public Color Foreground { get; set; } = Colors.White;

    /// <summary>What a text and a badge are drawn on; transparent for nothing under a text.</summary>
    public Color Background { get; set; } = Colors.Transparent;

    /// <summary>The room between a text and the edge of what it is drawn on, in points.</summary>
    public float Padding { get; set; } = 2;

    /// <summary>The width of a progress bar, in points.</summary>
    public float BarWidth { get; set; } = 112;

    /// <summary>The height of a progress bar, in points.</summary>
    public float BarHeight { get; set; } = 8;

    /// <summary>The part of a progress bar its value fills.</summary>
    public Color BarFill { get; set; } = Color.FromRgba(226, 86, 75);

    /// <summary>The part of a progress bar its value does not reach.</summary>
    public Color BarBackground { get; set; } = Color.FromRgba(29, 31, 34);

    /// <summary>The width and height of an icon, in points.</summary>
    public float IconSize { get; set; } = 32;

    /// <summary>What a badge's number is drawn on.</summary>
    public Color BadgeBackground { get; set; } = Color.FromRgba(226, 86, 75);

    /// <summary>The room between the controls one above another, in points.</summary>
    public float Gap { get; set; } = 4;
}
