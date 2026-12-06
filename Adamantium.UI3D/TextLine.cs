using Adamantium.Fonts;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;

namespace Adamantium.UI3D;

/// <summary>A line of a control's text: laid out again only when its text, font or size changes, its glyphs taken again
/// only when the atlas has drawn more of them.</summary>
internal sealed class TextLine : IDisposable
{
    private TextLayout _layout;
    private Typeface _typeface;
    private string _text;
    private float _fontSize;
    private FrozenGlyphRun _glyphs;
    private bool _isLaidOutAgain;

    /// <summary>The size of the text laid out, in whole pixels; nothing for no text.</summary>
    public SizeF Size { get; private set; }

    /// <summary>Lays out <paramref name="text"/> in the font of <paramref name="fontFamily"/>, <paramref name="points"/>
    /// big; its <see cref="Size"/>.</summary>
    public SizeF Measure(string text, string fontFamily, float points, ILayoutContext context)
    {
        if (string.IsNullOrEmpty(text) || context.TypefaceOf(fontFamily) is not { } typeface)
        {
            _text = null;
            Size = default;
            return Size;
        }

        if (typeface != _typeface)
        {
            _layout?.Dispose();
            _layout = new TextLayout(typeface, typeface.Fonts[0]);
            _typeface = typeface;
            _text = null;
        }

        var fontSize = points * context.Scale;
        if (text != _text || fontSize != _fontSize)
        {
            var size = _layout.ProcessText(text, fontSize, new Size<double>(double.NaN, double.NaN), TextWrapping.NoWrap,
                TextTrimming.None, HorizontalTextAlignment.Left, VerticalTextAlignment.Top);
            _text = text;
            _fontSize = fontSize;
            Size = new SizeF(MathF.Ceiling((float)size.Width), MathF.Ceiling((float)size.Height));
            _isLaidOutAgain = true;
        }

        return Size;
    }

    /// <summary>Draws the text measured last, its top left corner at <paramref name="origin"/>.</summary>
    public void Draw(IDrawingContext context, Vector2F origin, Color color)
    {
        if (_text == null)
        {
            return;
        }

        if (_glyphs == null || _isLaidOutAgain || _glyphs.IsStale || _layout.NeedsGlyphRefresh)
        {
            _glyphs = _layout.BuildGlyphRun(context.GraphicsDevice, null);
            _isLaidOutAgain = false;
        }

        context.DrawText(_glyphs, origin, color);
    }

    public void Dispose()
    {
        _layout?.Dispose();
        _layout = null;
        _typeface = null;
        _text = null;
        _glyphs = null;
    }
}
