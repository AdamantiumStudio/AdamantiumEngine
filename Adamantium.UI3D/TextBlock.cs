using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>A line of text over its entity: a name, a title, what the entity is. Drawn on the style's background, with
/// its padding round it.</summary>
[ViewModel]
public sealed partial class TextBlock : UIComponent3D
{
    private readonly TextLine _line = new();

    /// <summary>The text shown; nothing for null or empty.</summary>
    [Bindable]
    public partial string Text { get; set; }

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context)
    {
        var style = ShownStyle;
        var text = _line.Measure(Text, style, context);
        var padding = Pixels(style.Padding, context.Scale) * 2;
        return text.Width == 0 ? default : new SizeF(text.Width + padding, text.Height + padding);
    }

    protected override void OnRender(IDrawingContext context)
    {
        var style = ShownStyle;
        var bounds = Bounds;
        if (bounds.Width <= 0)
        {
            return;
        }

        if (style.Background.A > 0)
        {
            context.DrawRectangle(bounds, style.Background);
        }

        var padding = Pixels(style.Padding, context.Scale);
        _line.Draw(context, new Vector2F(bounds.X + padding, bounds.Y + padding), style.Foreground);
    }

    protected override void OnRelease() => _line.Dispose();
}
