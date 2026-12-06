using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>A bar filled from the left as far as its value is from its minimum towards its maximum: health, mana, how far
/// a task has come. 112 by 8 points unless given its own <see cref="UIComponent3D.Width"/> and
/// <see cref="UIComponent3D.Height"/>.</summary>
public sealed class ProgressBar3D : UIComponent3D
{
    public static readonly AdamantiumProperty ValueProperty = AdamantiumProperty.Register(nameof(Value),
        typeof(float), typeof(ProgressBar3D), new PropertyMetadata(0f));

    public static readonly AdamantiumProperty MinimumProperty = AdamantiumProperty.Register(nameof(Minimum),
        typeof(float), typeof(ProgressBar3D), new PropertyMetadata(0f));

    public static readonly AdamantiumProperty MaximumProperty = AdamantiumProperty.Register(nameof(Maximum),
        typeof(float), typeof(ProgressBar3D), new PropertyMetadata(1f));

    public static readonly AdamantiumProperty FillProperty = AdamantiumProperty.Register(nameof(Fill),
        typeof(Color), typeof(ProgressBar3D), new PropertyMetadata(Color.FromRgba(226, 86, 75)));

    public static readonly AdamantiumProperty TrackProperty = AdamantiumProperty.Register(nameof(Track),
        typeof(Color), typeof(ProgressBar3D), new PropertyMetadata(Color.FromRgba(29, 31, 34)));

    /// <summary>The value shown.</summary>
    public float Value
    {
        get => GetValue<float>(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>The value of an empty bar.</summary>
    public float Minimum
    {
        get => GetValue<float>(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>The value of a full bar.</summary>
    public float Maximum
    {
        get => GetValue<float>(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>The part its value fills.</summary>
    public Color Fill
    {
        get => GetValue<Color>(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>The part its value does not reach.</summary>
    public Color Track
    {
        get => GetValue<Color>(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    /// <summary>How much of the bar is filled, from 0 to 1; nothing when the maximum is not above the minimum.</summary>
    public float Filled
    {
        get
        {
            var minimum = Minimum;
            var maximum = Maximum;
            return maximum > minimum ? Math.Clamp((Value - minimum) / (maximum - minimum), 0, 1) : 0;
        }
    }

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context) =>
        new(Pixels(112, context.Scale), Pixels(8, context.Scale));

    protected override void OnRender(IDrawingContext context)
    {
        var bounds = Bounds;
        context.DrawRectangle(bounds, Track);
        var filled = MathF.Round(bounds.Width * Filled);
        if (filled > 0)
        {
            context.DrawRectangle(new RectangleF(bounds.X, bounds.Y, filled, bounds.Height), Fill);
        }
    }
}
