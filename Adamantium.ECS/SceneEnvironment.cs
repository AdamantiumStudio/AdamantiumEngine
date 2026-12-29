using Adamantium.MVVM;

namespace Adamantium.ECS;

/// <summary>What a scene itself keeps: its time, in hours since its start, how many times as fast as life it goes, how
/// its frame is brought to the screen, the light every surface gets whatever the lights in it - with a skybox, the
/// skybox lights the physically based surfaces instead - what it is drawn over where no surface is, and the gravity its
/// game pulls by instead of the project's, when it has its own (down is +Y).</summary>
[ViewModel]
public sealed partial class SceneEnvironment
{
    /// <summary>The default share of the light that spreads into the glow.</summary>
    public const float DefaultGlow = 0.04f;

    /// <summary>The default speed of the time: an hour a minute.</summary>
    public const double DefaultTimeSpeed = 60;

    /// <summary>The fastest the time goes back.</summary>
    public const double LeastTimeSpeed = -MostTimeSpeed;

    /// <summary>The fastest the time goes on: a year in a little over five minutes.</summary>
    public const double MostTimeSpeed = 100_000;

    /// <summary>The default strength of the ambient light.</summary>
    public const float DefaultAmbientIntensity = 0.1f;

    /// <summary>The default color of the ambient light: a little bluish, as the sky's.</summary>
    public static readonly Vector3F DefaultAmbientColor = new(0.8f, 0.8f, 1);

    /// <summary>The default gravity of a scene with its own: the Earth's. Down is +Y.</summary>
    public static readonly Vector3F DefaultGravity = new(0, 9.81f, 0);

    public SceneEnvironment()
    {
        Glow = DefaultGlow;
        TimeSpeed = DefaultTimeSpeed;
        AmbientColor = DefaultAmbientColor;
        AmbientIntensity = DefaultAmbientIntensity;
        Gravity = DefaultGravity;
    }

    [Bindable]
    public partial double Time { get; set; }

    [Bindable]
    public partial double TimeSpeed { get; set; }

    /// <summary>Whether the scene is lit in linear light without a ceiling, then brought to the screen by the AgX tone
    /// curve - bright colors go to white as on film - its brightest light spreading into a glow. Off, every surface is
    /// drawn straight into the frame, as the screen shows it.</summary>
    [Bindable]
    public partial bool HighDynamicRange { get; set; }

    /// <summary>Whether physically based surfaces, but for matte ones, mirror what is round them, found by rays where
    /// the graphics card traces them, in place of the environment map alone.</summary>
    [Bindable]
    public partial bool HasTracedReflections { get; set; }

    /// <summary>How many stops brighter the light is taken before the tone curve; 0 takes it as it is.</summary>
    [Bindable]
    public partial float Exposure { get; set; }

    /// <summary>The share of the light that spreads into the glow, 0 to 1, in a high dynamic range frame.</summary>
    [Bindable]
    public partial float Glow { get; set; }

    [Bindable]
    public partial Vector3F AmbientColor { get; set; }

    [Bindable]
    public partial float AmbientIntensity { get; set; }

    [Bindable]
    public partial Vector3F BackgroundColor { get; set; }

    [Bindable]
    public partial bool HasOwnGravity { get; set; }

    [Bindable]
    public partial Vector3F Gravity { get; set; }

    public Vector3F Ambient => AmbientColor * AmbientIntensity;
}
