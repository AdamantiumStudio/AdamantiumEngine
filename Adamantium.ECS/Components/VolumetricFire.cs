using Adamantium.Graphics.VisualEffects;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>A fire burning in a box on its entity, drawn as a volume of rising noise: real depth seen from every side.
/// It stands on the entity's place: the box's foot is there, the flame rising above it.</summary>
[ViewModel]
[InspectorComponent(ComponentGroups.Effects, Icon = "VolumetricFireIcon")]
public partial class VolumetricFire : ActivatableComponent, IVolumetricFireSettings
{
    public VolumetricFire()
    {
        Size = new Vector3F(1, 2, 1);
        Brightness = 8;
        RiseSpeed = 1.6f;
        NoiseScale = 9f;
        Detail = 5;
        Turbulence = 0.6f;
        Seed = 1;
        IsPlaying = true;
    }

    /// <summary>Whether the flame moves; stopped, it stands as it was.</summary>
    [Bindable]
    public partial bool IsPlaying { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F Size { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Brightness { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float RiseSpeed { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float NoiseScale { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial int Detail { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Turbulence { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial uint Seed { get; set; }
}
