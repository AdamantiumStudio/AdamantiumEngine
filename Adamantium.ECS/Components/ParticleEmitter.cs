using Adamantium.Graphics.Particles;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>Particles its entity emits from where it is, simulated and drawn on the card; its fields are the whole of
/// what they do and look like, a fire as it is made.</summary>
[ViewModel]
[InspectorComponent(ComponentGroups.Effects, Icon = "ParticleEmitterIcon")]
public partial class ParticleEmitter : ActivatableComponent, IParticleSettings
{
    public ParticleEmitter()
    {
        Capacity = 1024;
        Rate = 120;
        Shape = ParticleShape.Line;
        ShapeSize = new Vector3F(0.3f, 0, 0);
        Space = ParticleSpace.World;
        Direction = new Vector3F(0, 1, 0);
        Spread = 10;
        SpeedMin = 0.8f;
        SpeedMax = 1.4f;
        LifeMin = 0.6f;
        LifeMax = 1f;
        SpinMin = -60;
        SpinMax = 60;
        Gravity = new Vector3F(0, 2, 0);
        Drag = 1;
        Turbulence = 3;
        TurbulenceScale = 2;
        SizeStart = 0.3f;
        SizeMiddle = 0.22f;
        SizeEnd = 0.06f;
        // Brighter than white, as flames are: a high dynamic range scene makes them glow.
        ColorStart = new Vector3F(2, 0.9f, 0.3f);
        ColorMiddle = new Vector3F(1.6f, 0.35f, 0.05f);
        ColorEnd = new Vector3F(0.5f, 0.05f, 0.01f);
        OpacityStart = 0.6f;
        OpacityMiddle = 0.5f;
        OpacityEnd = 0;
        Middle = 0.3f;
        IsAdditive = true;
        Softness = 1;
        Look = ParticleLook.Flame;
        Seed = 1;
        IsPlaying = true;
    }

    /// <summary>Whether its particles are emitted and move; stopped, they stand where they are.</summary>
    [Bindable]
    public partial bool IsPlaying { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial int Capacity { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Rate { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial ParticleShape Shape { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F ShapeSize { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial ParticleSpace Space { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F Direction { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Spread { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial bool IsFlat { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float SpeedMin { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float SpeedMax { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float LifeMin { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float LifeMax { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float SpinMin { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float SpinMax { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F Gravity { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Drag { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Turbulence { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float TurbulenceScale { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float SizeStart { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float SizeMiddle { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float SizeEnd { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float SizeSpread { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F ColorStart { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F ColorMiddle { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial Vector3F ColorEnd { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float OpacityStart { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float OpacityMiddle { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float OpacityEnd { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Middle { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial bool IsAdditive { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial float Softness { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial ParticleLook Look { get; set; }

    /// <inheritdoc/>
    [Bindable]
    public partial uint Seed { get; set; }
}
