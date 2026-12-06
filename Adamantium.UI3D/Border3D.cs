using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI3D;

/// <summary>A background with a padding round one child: the plate under a name and a bar.</summary>
public class Border3D : UIComponent3D
{
    public static readonly AdamantiumProperty ChildProperty = AdamantiumProperty.Register(nameof(Child),
        typeof(IUIComponent3D), typeof(Border3D), new PropertyMetadata(null, OnChildChanged));

    public static readonly AdamantiumProperty BackgroundProperty = AdamantiumProperty.Register(nameof(Background),
        typeof(Color), typeof(Border3D), new PropertyMetadata(Colors.Transparent));

    public static readonly AdamantiumProperty PaddingProperty = AdamantiumProperty.Register(nameof(Padding),
        typeof(Thickness), typeof(Border3D), new PropertyMetadata(default(Thickness)));

    /// <summary>What it holds.</summary>
    [Content]
    public IUIComponent3D Child
    {
        get => GetValue<IUIComponent3D>(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    /// <summary>What it is drawn on; transparent for nothing.</summary>
    public Color Background
    {
        get => GetValue<Color>(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>The room between its edge and its child, in points.</summary>
    public Thickness Padding
    {
        get => GetValue<Thickness>(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context)
    {
        var padding = Pixels(Padding, context.Scale);
        _padding = padding;
        var across = (float)(padding.Left + padding.Right);
        var down = (float)(padding.Top + padding.Bottom);
        var child = Child;
        if (child == null)
        {
            return new SizeF(across, down);
        }

        child.Measure(new SizeF(availableSize.Width - across, availableSize.Height - down), context);
        return new SizeF(child.DesiredSize.Width + across, child.DesiredSize.Height + down);
    }

    // Its child within the padding, standing there by its own alignment.
    protected override SizeF ArrangeOverride(SizeF finalSize)
    {
        var bounds = Bounds;
        Child?.Arrange(new RectangleF(bounds.X + (float)_padding.Left, bounds.Y + (float)_padding.Top,
            MathF.Max(0, finalSize.Width - (float)(_padding.Left + _padding.Right)),
            MathF.Max(0, finalSize.Height - (float)(_padding.Top + _padding.Bottom))));
        return finalSize;
    }

    protected override void OnRender(IDrawingContext context)
    {
        context.DrawRectangle(Bounds, Background);
    }

    // The padding in pixels, as last measured.
    private Thickness _padding;

    private static void OnChildChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is not Border3D border)
        {
            return;
        }

        if (e.OldValue is IUIComponent3D old)
        {
            border.RemoveVisualChild(old);
        }

        if (e.NewValue is IUIComponent3D added)
        {
            border.AddVisualChild(added);
        }
    }
}
