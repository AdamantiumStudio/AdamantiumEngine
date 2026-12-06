using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI3D;

/// <summary>A number on a background: a level, how many are in a stack. Its number is a <see cref="TextBlock3D"/> of
/// its own, in the font, size and color it inherits; at least as wide as it is high; nothing for 0.</summary>
public sealed class Badge3D : UIComponent3D
{
    public static readonly AdamantiumProperty CountProperty = AdamantiumProperty.Register(nameof(Count),
        typeof(int), typeof(Badge3D), new PropertyMetadata(0, OnCountChanged));

    public static readonly AdamantiumProperty BackgroundProperty = AdamantiumProperty.Register(nameof(Background),
        typeof(Color), typeof(Badge3D), new PropertyMetadata(Color.FromRgba(226, 86, 75)));

    public static readonly AdamantiumProperty PaddingProperty = AdamantiumProperty.Register(nameof(Padding),
        typeof(Thickness), typeof(Badge3D), new PropertyMetadata(new Thickness(2)));

    private readonly TextBlock3D _number = new();

    public Badge3D()
    {
        AddVisualChild(_number);
    }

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
        _number.Measure(availableSize, context);
        var text = _number.DesiredSize;
        if (text.Width <= 0)
        {
            return default;
        }

        var padding = Pixels(Padding, context.Scale);
        var height = text.Height + (float)(padding.Top + padding.Bottom);
        return new SizeF(MathF.Max(text.Width + (float)(padding.Left + padding.Right), height), height);
    }

    // The number in the middle.
    protected override SizeF ArrangeOverride(SizeF finalSize)
    {
        var bounds = Bounds;
        var text = _number.DesiredSize;
        _number.Arrange(new RectangleF(MathF.Round(bounds.X + (finalSize.Width - text.Width) / 2),
            MathF.Round(bounds.Y + (finalSize.Height - text.Height) / 2), text.Width, text.Height));
        return finalSize;
    }

    protected override void OnRender(IDrawingContext context)
    {
        context.DrawRectangle(Bounds, Background);
    }

    private static void OnCountChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is Badge3D badge)
        {
            badge._number.Text = e.NewValue is int count && count != 0 ? count.ToString() : null;
        }
    }
}
