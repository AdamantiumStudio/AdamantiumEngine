using Adamantium.Graphics;
using Adamantium.Graphics.Core.Assets;
using Adamantium.MVVM;

namespace Adamantium.ECS;

/// <summary>How a scene is lit and shown beyond its lights: the skybox round it, which physical surfaces take their light
/// and reflections from, and how the frame is brought to the screen. Each scene has its own, saved with it.</summary>
[ViewModel]
public sealed partial class SceneEnvironment
{
    /// <summary>The default share of the light that spreads into the glow.</summary>
    public const float DefaultGlow = 0.04f;

    public SceneEnvironment()
    {
        SkyboxStrength = 1;
        Glow = DefaultGlow;
    }

    /// <summary>The skybox round the scene: a cube of what lies far off on every side, in linear light. None leaves the
    /// frame's clear color behind the scene and its ambient light on it.</summary>
    [Bindable]
    public partial Texture Skybox { get; set; }

    /// <summary>The asset the skybox was loaded from, which the scene's file keeps; none for a skybox made in code.
    /// </summary>
    [Bindable]
    public partial string SkyboxAsset { get; set; }

    /// <summary>How <see cref="SkyboxAsset"/> is loaded: kept, as a picture of colors - an 8-bit one decoded from sRGB, a
    /// floating one linear already.</summary>
    public static TextureLoadOptions SkyboxLoadOptions => new() { AllowDuplication = false, ColorSpace = TextureColorSpace.Srgb };

    /// <summary>How bright the skybox is, as a light and as a background: 1 as it is.</summary>
    [Bindable]
    public partial float SkyboxStrength { get; set; }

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
