using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>A number on the style's badge background over its entity: a level, how many are in a stack. At least as wide
/// as it is high.</summary>
[ViewModel]
public sealed partial class Badge : UIComponent3D
{
    private readonly TextLine _line = new();
    private int _written;
    private string _text;

    /// <summary>The number shown; nothing is shown for 0.</summary>
    [Bindable]
    public partial int Count { get; set; }

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context)
    {
        var style = ShownStyle;
        var text = _line.Measure(CountText(), style, context);
        if (text.Width == 0)
        {
            return default;
        }

        var padding = Pixels(style.Padding, context.Scale) * 2;
        var height = text.Height + padding;
        return new SizeF(MathF.Max(text.Width + padding, height), height);
    }

    protected override void OnRender(IDrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width <= 0)
        {
            return;
        }

        var style = ShownStyle;
        context.DrawRectangle(bounds, style.BadgeBackground);
        var text = _line.Size;
        _line.Draw(context, new Vector2F(MathF.Round(bounds.X + (bounds.Width - text.Width) / 2),
            MathF.Round(bounds.Y + (bounds.Height - text.Height) / 2)), style.Foreground);
    }

    protected override void OnRelease() => _line.Dispose();

    // The number as text, written again only when it changes.
    private string CountText()
    {
        if (Count == 0)
        {
            return null;
        }

        if (_text == null || _written != Count)
        {
            _written = Count;
            _text = Count.ToString();
        }

        return _text;
    }
}
