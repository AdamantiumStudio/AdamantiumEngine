using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;

namespace Adamantium.UI3D;

/// <summary>What a <see cref="UIComponent3D"/> draws itself with, in pixels of the screen, Y down: where it draws, its
/// entity's depth and whether it is seen through walls are the context's to keep.</summary>
public interface IDrawingContext
{
    /// <summary>Pixels a point: a style's sizes are in points.</summary>
    float Scale { get; }

    /// <summary>The device the frame is drawn on: what a text's glyphs are built for.</summary>
    IGraphicsDevice GraphicsDevice { get; }

    /// <summary>Fills <paramref name="rectangle"/> with <paramref name="color"/>.</summary>
    void DrawRectangle(RectangleF rectangle, Color color);

    /// <summary>Draws <paramref name="picture"/> stretched over <paramref name="rectangle"/>.</summary>
    void DrawImage(Texture picture, RectangleF rectangle);

    /// <summary>Draws the glyphs of <paramref name="glyphs"/> in <paramref name="color"/>, their layout's top left corner at
    /// <paramref name="origin"/>.</summary>
    void DrawText(FrozenGlyphRun glyphs, Vector2F origin, Color color);
}
