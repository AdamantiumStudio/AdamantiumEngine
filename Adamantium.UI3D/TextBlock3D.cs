using Adamantium.Fonts;
using Adamantium.Graphics.Fonts;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>A line of text: a name, a title, what the entity is. In its font, size and color, inherited from the
/// controls it is in. Laid out again only when its text, font or size changes; its glyphs taken again only when the
/// atlas has drawn more of them.</summary>
public sealed class TextBlock3D : UIComponent3D
{
    public static readonly AdamantiumProperty TextProperty = AdamantiumProperty.Register(nameof(Text),
        typeof(string), typeof(TextBlock3D), new PropertyMetadata(null));

    private TextLayout _layout;
    private Typeface _typeface;
    private string _laidOut;
    private float _laidOutSize;
    private SizeF _size;
    private FrozenGlyphRun _glyphs;
    private bool _isLaidOutAgain;

    /// <summary>The text shown; nothing for null or empty.</summary>
    [Content]
    public string Text
    {
        get => GetValue<string>(TextProperty);
        set => SetValue(TextProperty, value);
    }

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context)
    {
        var text = Text;
        if (string.IsNullOrEmpty(text) || context.TypefaceOf(FontFamily) is not { } typeface)
        {
            _laidOut = null;
            return default;
        }

        if (typeface != _typeface)
        {
            _layout?.Dispose();
            _layout = new TextLayout(typeface, typeface.Fonts[0]);
            _typeface = typeface;
            _laidOut = null;
        }

        var fontSize = FontSize * context.Scale;
        if (text != _laidOut || fontSize != _laidOutSize)
        {
            var size = _layout.ProcessText(text, fontSize, new Size<double>(double.NaN, double.NaN), TextWrapping.NoWrap,
                TextTrimming.None, HorizontalTextAlignment.Left, VerticalTextAlignment.Top);
            _laidOut = text;
            _laidOutSize = fontSize;
            _size = new SizeF(MathF.Ceiling((float)size.Width), MathF.Ceiling((float)size.Height));
            _isLaidOutAgain = true;
        }

        return _size;
    }

    protected override void OnRender(IDrawingContext context)
    {
        var bounds = Bounds;
        if (_laidOut == null || bounds.Width <= 0)
        {
            return;
        }

        if (_glyphs == null || _isLaidOutAgain || _glyphs.IsStale || _layout.NeedsGlyphRefresh)
        {
            _glyphs = _layout.BuildGlyphRun(context.GraphicsDevice, null);
            _isLaidOutAgain = false;
        }

        context.DrawText(_glyphs, new Vector2F(bounds.X, bounds.Y), Foreground);
    }

    protected override void OnRelease()
    {
        _layout?.Dispose();
        _layout = null;
        _typeface = null;
        _laidOut = null;
        _glyphs = null;
    }
}
