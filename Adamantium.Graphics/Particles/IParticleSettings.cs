namespace Adamantium.Graphics.Particles;

/// <summary>What a particle system emits and how its particles move and look: kept by whoever owns the system - a
/// scene's component, a control - and read by it every step.</summary>
public interface IParticleSettings
{
    /// <summary>How many particles may live at once; more asked for wait until some die.</summary>
    int Capacity { get; }

    /// <summary>How many particles are emitted a second; 0 emits none, the living ones going on.</summary>
    float Rate { get; }

    /// <summary>Where on the emitter particles start.</summary>
    ParticleShape Shape { get; }

    /// <summary>The shape's size, in meters, as <see cref="ParticleShape"/> reads it.</summary>
    Vector3F ShapeSize { get; }

    /// <summary>What particles move in once emitted.</summary>
    ParticleSpace Space { get; }

    /// <summary>Which way particles start moving, in the emitter's axes.</summary>
    Vector3F Direction { get; }

    /// <summary>In degrees: how far from <see cref="Direction"/> a particle may start moving; 180 any way at all.</summary>
    float Spread { get; }

    /// <summary>Whether particles start moving and swirl within the emitter's XY plane only, as a 2D effect wants; else
    /// in a cone, and through space.</summary>
    bool IsFlat { get; }

    /// <summary>In meters a second: the least a particle starts moving at.</summary>
    float SpeedMin { get; }

    /// <summary>In meters a second: the most a particle starts moving at.</summary>
    float SpeedMax { get; }

    /// <summary>In seconds: the least a particle lives.</summary>
    float LifeMin { get; }

    /// <summary>In seconds: the most a particle lives.</summary>
    float LifeMax { get; }

    /// <summary>In degrees a second: the least a particle turns at, the wrong way below 0.</summary>
    float SpinMin { get; }

    /// <summary>In degrees a second: the most a particle turns at.</summary>
    float SpinMax { get; }

    /// <summary>In meters a second each second: what pulls every particle, the same everywhere - weight, a wind, heat.</summary>
    Vector3F Gravity { get; }

    /// <summary>How fast particles lose their speed through the air: 0 not at all.</summary>
    float Drag { get; }

    /// <summary>How strongly particles are swirled about, in meters a second each second; 0 not at all.</summary>
    float Turbulence { get; }

    /// <summary>How small the swirls are: more makes more of them, each smaller.</summary>
    float TurbulenceScale { get; }

    /// <summary>In meters: how big a particle is as it starts.</summary>
    float SizeStart { get; }

    /// <summary>In meters: how big a particle is in the middle of its life.</summary>
    float SizeMiddle { get; }

    /// <summary>In meters: how big a particle is as it dies.</summary>
    float SizeEnd { get; }

    /// <summary>How far each particle's own size falls either way of the sizes above, as a part of them: 0.5 makes some
    /// half as big and some half as big again, as near and far snowflakes are.</summary>
    float SizeSpread { get; }

    /// <summary>A particle's color as it starts, linear.</summary>
    Vector3F ColorStart { get; }

    /// <summary>A particle's color in the middle of its life, linear.</summary>
    Vector3F ColorMiddle { get; }

    /// <summary>A particle's color as it dies, linear.</summary>
    Vector3F ColorEnd { get; }

    /// <summary>How opaque a particle is as it starts: 0 to 1.</summary>
    float OpacityStart { get; }

    /// <summary>How opaque a particle is in the middle of its life: 0 to 1.</summary>
    float OpacityMiddle { get; }

    /// <summary>How opaque a particle is as it dies: 0 to 1.</summary>
    float OpacityEnd { get; }

    /// <summary>Where along a particle's life its middle is: more than 0, less than 1.</summary>
    float Middle { get; }

    /// <summary>Whether a particle's light is added to what is behind it - fire, sparks; else it is laid over it - smoke.</summary>
    bool IsAdditive { get; }

    /// <summary>How much of a particle fades out toward its rim: near 0 a hard disc, 1 soft from its center.</summary>
    float Softness { get; }

    /// <summary>What a particle looks like within its quad: a disc, or a flame's tongue.</summary>
    ParticleLook Look { get; }

    /// <summary>The seed of its randomness: the same settings and seed play the same way.</summary>
    uint Seed { get; }
}
