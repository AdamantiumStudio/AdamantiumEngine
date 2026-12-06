using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>A bar over its entity, filled from the left as far as its value is from its minimum towards its maximum:
/// health, mana, how far a task has come. As big as the style's bar.</summary>
[ViewModel]
public sealed partial class ProgressBar : UIComponent3D
{
    public ProgressBar()
    {
        Maximum = 1;
    }

    /// <summary>The value shown.</summary>
    [Bindable]
    public partial float Value { get; set; }

    /// <summary>The value of an empty bar.</summary>
    [Bindable]
    public partial float Minimum { get; set; }

    /// <summary>The value of a full bar.</summary>
    [Bindable]
    public partial float Maximum { get; set; }

    /// <summary>How much of the bar is filled, from 0 to 1; nothing when the maximum is not above the minimum.</summary>
    public float Filled => Maximum > Minimum ? Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1) : 0;

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context)
    {
        var style = ShownStyle;
        return new SizeF(Pixels(style.BarWidth, context.Scale), Pixels(style.BarHeight, context.Scale));
    }

    protected override void OnRender(IDrawingContext context)
    {
        var bounds = Bounds;
        var style = ShownStyle;
        context.DrawRectangle(bounds, style.BarBackground);
        var filled = MathF.Round(bounds.Width * Filled);
        if (filled > 0)
        {
            context.DrawRectangle(new RectangleF(bounds.X, bounds.Y, filled, bounds.Height), style.BarFill);
        }
    }
}
