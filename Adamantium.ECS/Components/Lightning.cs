using Adamantium.Graphics.VisualEffects;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>Lightning striking from its entity to a point away from it, again and again: each strike a new jagged,
/// branching channel, its leader growing down it, then its return strokes flashing.</summary>
[ViewModel]
[InspectorComponent(ComponentGroups.Effects, Icon = "LightningIcon")]
public partial class Lightning : ActivatableComponent, ILightningSettings
{
    public Lightning()
    {
        // Eight meters down: the world's up is -Y.
        Target = new Vector3F(0, 8, 0);
        Thickness = 0.015f;
        // Far brighter than white: a high dynamic range scene makes it glow.
        Brightness = 8;
        Color = new Vector3F(0.55f, 0.65f, 1f);
        Jaggedness = 0.22f;
        Branching = 0.6f;
        // Narrow: the scene's glow spreads its light far wider, with no seams between its pieces.
        Glow = 1.5f;
        Interval = 2.5f;
        Strokes = 3;
        Seed = 1;
        IsPlaying = true;
    }

    /// <summary>Whether it strikes; stopped, it strikes no more.</summary>
    [Bindable]
    public partial bool IsPlaying { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F Target { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Thickness { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Brightness { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F Color { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Jaggedness { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Branching { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Glow { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Interval { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial int Strokes { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial uint Seed { get; set; }
}
