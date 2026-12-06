using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>A number on a background: a level, how many are in a stack. At least as wide as it is high; nothing for 0.
/// </summary>
public sealed class Badge3D : UIComponent3D
{
    public static readonly AdamantiumProperty CountProperty = AdamantiumProperty.Register(nameof(Count),
        typeof(int), typeof(Badge3D), new PropertyMetadata(0));

    public static readonly AdamantiumProperty BackgroundProperty = AdamantiumProperty.Register(nameof(Background),
        typeof(Color), typeof(Badge3D), new PropertyMetadata(Color.FromRgba(226, 86, 75)));

    public static readonly AdamantiumProperty PaddingProperty = AdamantiumProperty.Register(nameof(Padding),
        typeof(Thickness), typeof(Badge3D), new PropertyMetadata(new Thickness(2)));

    private readonly TextLine _line = new();
    private int _written;
    private string _text;

    /// <summary>The number shown; nothing is shown for 0.</summary>
    public int Count
    {
        get => GetValue<int>(CountProperty);
        set => SetValue(CountProperty, value);
    }

    /// <summary>What the number is drawn on.</summary>
    public Color Background
    {
        get => GetValue<Color>(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>The room round the number, in points.</summary>
    public Thickness Padding
    {
        get => GetValue<Thickness>(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context)
    {
        var text = _line.Measure(CountText(), FontFamily, FontSize, context);
        if (text.Width == 0)
        {
            return default;
        }

        var padding = Pixels(Padding, context.Scale);
        var height = text.Height + (float)(padding.Top + padding.Bottom);
        return new SizeF(MathF.Max(text.Width + (float)(padding.Left + padding.Right), height), height);
    }

    protected override void OnRender(IDrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width <= 0)
        {
            return;
        }

        context.DrawRectangle(bounds, Background);
        var text = _line.Size;
        _line.Draw(context, new Vector2F(MathF.Round(bounds.X + (bounds.Width - text.Width) / 2),
            MathF.Round(bounds.Y + (bounds.Height - text.Height) / 2)), Foreground);
    }

    protected override void OnRelease() => _line.Dispose();

    // The number as text, written again only when it changes.
    private string CountText()
    {
        var count = Count;
        if (count == 0)
        {
            return null;
        }

        if (_text == null || _written != count)
        {
            _written = count;
            _text = count.ToString();
        }

        return _text;
    }
}
