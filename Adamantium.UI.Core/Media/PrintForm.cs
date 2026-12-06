namespace Adamantium.UI.Core.Media;

/// <summary>How a print puts a brush on paper.</summary>
public enum PrintForm
{
    /// <summary>Drawn by the GPU alone, so printed as a picture of what it paints - never left out.</summary>
    Picture,

    /// <summary>Written as vector shapes and colors by every print.</summary>
    Vector,

    /// <summary>Not printed: it belongs to the screen, not to the page, or paints nothing of its own.</summary>
    None,
}
