using Adamantium.MVVM;

namespace Adamantium.ECS;

/// <summary>What a scene itself keeps: its time, in hours since its start, how many times as fast as life it goes, and how its frame is brought to the screen.</summary>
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

    public SceneEnvironment()
    {
        Glow = DefaultGlow;
        TimeSpeed = DefaultTimeSpeed;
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

    /// <summary>How many stops brighter the light is taken before the tone curve; 0 takes it as it is.</summary>
    [Bindable]
    public partial float Exposure { get; set; }

    /// <summary>The share of the light that spreads into the glow, 0 to 1, in a high dynamic range frame.</summary>
    [Bindable]
    public partial float Glow { get; set; }
}
