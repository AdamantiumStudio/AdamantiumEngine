using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>A line of text: a name, a title, what the entity is. In its font, size and color, inherited from the
/// controls it is in.</summary>
public sealed class TextBlock3D : UIComponent3D
{
    public static readonly AdamantiumProperty TextProperty = AdamantiumProperty.Register(nameof(Text),
        typeof(string), typeof(TextBlock3D), new PropertyMetadata(null));

    private readonly TextLine _line = new();

    /// <summary>The text shown; nothing for null or empty.</summary>
    [Content]
    public string Text
    {
        get => GetValue<string>(TextProperty);
        set => SetValue(TextProperty, value);
    }

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context) =>
        _line.Measure(Text, FontFamily, FontSize, context);

    protected override void OnRender(IDrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width > 0)
        {
            _line.Draw(context, new Vector2F(bounds.X, bounds.Y), Foreground);
        }
    }

    protected override void OnRelease() => _line.Dispose();
}
