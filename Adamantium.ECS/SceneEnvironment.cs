using Adamantium.MVVM;

namespace Adamantium.ECS;

/// <summary>How a scene's frame is brought to the screen. Each scene has its own, saved with it; what lies round it is
/// its <see cref="Components.Skybox"/>.</summary>
[ViewModel]
public sealed partial class SceneEnvironment
{
    /// <summary>The default share of the light that spreads into the glow.</summary>
    public const float DefaultGlow = 0.04f;

    public SceneEnvironment()
    {
        Glow = DefaultGlow;
    }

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
