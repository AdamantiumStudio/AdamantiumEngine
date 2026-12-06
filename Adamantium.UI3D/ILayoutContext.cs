using Adamantium.Fonts;
using Adamantium.Graphics.Core.Assets;

namespace Adamantium.UI3D;

/// <summary>What a <see cref="UIComponent3D"/> measures itself with.</summary>
public interface ILayoutContext
{
    /// <summary>Pixels a point: a style's sizes are in points.</summary>
    float Scale { get; }

    /// <summary>The assets the scene's pictures are loaded from.</summary>
    IAssetService Assets { get; }

    /// <summary>The installed font of <paramref name="family"/>, or of the system's interface font for null, empty or a
    /// family not installed; null when there is none.</summary>
    Typeface TypefaceOf(string family);
}
