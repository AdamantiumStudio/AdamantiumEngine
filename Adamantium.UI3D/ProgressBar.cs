using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>A bar over its entity, filled from the left as far as its value is from its minimum towards its maximum:
/// health, mana, how far a task has come.</summary>
[ViewModel]
public sealed partial class ProgressBar : Control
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
}
