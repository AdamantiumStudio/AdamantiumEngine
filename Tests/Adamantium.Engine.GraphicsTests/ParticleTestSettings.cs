using Adamantium.Graphics.Particles;
using Adamantium.Mathematics;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Particle settings a test changes as it goes: white discs that stand still where they start, added to what is
/// behind them, living long.</summary>
public class ParticleTestSettings : IParticleSettings
{
    public int Capacity { get; set; } = 256;

    public float Rate { get; set; } = 100;

    public ParticleShape Shape { get; set; } = ParticleShape.Point;

    public Vector3<float> ShapeSize { get; set; }

    public ParticleSpace Space { get; set; } = ParticleSpace.World;

    public Vector3<float> Direction { get; set; } = new(1, 0, 0);

    public float Spread { get; set; }

    public bool IsFlat { get; set; }

    public float SpeedMin { get; set; }

    public float SpeedMax { get; set; }

    public float LifeMin { get; set; } = 100;

    public float LifeMax { get; set; } = 100;

    public float SpinMin { get; set; }

    public float SpinMax { get; set; }

    public Vector3<float> Gravity { get; set; }

    public float Drag { get; set; }

    public float Turbulence { get; set; }

    public float TurbulenceScale { get; set; } = 1;

    public float SizeStart { get; set; } = 0.2f;

    public float SizeMiddle { get; set; } = 0.2f;

    public float SizeEnd { get; set; } = 0.2f;

    public float SizeSpread { get; set; }

    public Vector3<float> ColorStart { get; set; } = new(1, 1, 1);

    public Vector3<float> ColorMiddle { get; set; } = new(1, 1, 1);

    public Vector3<float> ColorEnd { get; set; } = new(1, 1, 1);

    public float OpacityStart { get; set; } = 1;

    public float OpacityMiddle { get; set; } = 1;

    public float OpacityEnd { get; set; } = 1;

    public float Middle { get; set; } = 0.5f;

    public bool IsAdditive { get; set; } = true;

    public float Softness { get; set; } = 0.01f;

    public ParticleLook Look { get; set; } = ParticleLook.Disc;

    public uint Seed { get; set; } = 7;
}
