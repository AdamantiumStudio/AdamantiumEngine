using System.Xml.Serialization;
using Adamantium.ECS;
using Adamantium.Graphics;

namespace Adamantium.Engine.Scenes;

/// <summary>The scene's skybox and how its frame is brought to the screen, as its file keeps them; a file without the
/// section has the defaults.</summary>
public sealed class SceneEnvironmentEntry
{
    /// <summary>The asset of the skybox, by its name with its extension; none for no skybox.</summary>
    [XmlAttribute]
    public string Skybox { get; set; }

    [XmlAttribute]
    public float SkyboxStrength { get; set; } = 1;

    [XmlAttribute]
    public bool HighDynamicRange { get; set; }

    [XmlAttribute]
    public float Exposure { get; set; }

    [XmlAttribute]
    public float Glow { get; set; } = SceneEnvironment.DefaultGlow;

    /// <summary>The entry of <paramref name="environment"/>; null when it is as a new scene's, so the file leaves the
    /// section out.</summary>
    public static SceneEnvironmentEntry Of(SceneEnvironment environment)
    {
        var entry = new SceneEnvironmentEntry
        {
            Skybox = environment.SkyboxAsset,
            SkyboxStrength = environment.SkyboxStrength,
            HighDynamicRange = environment.HighDynamicRange,
            Exposure = environment.Exposure,
            Glow = environment.Glow
        };
        return entry.IsDefault ? null : entry;
    }

    /// <summary>Gives <paramref name="environment"/> the entry's settings and <paramref name="skybox"/>, loaded from its
    /// asset.</summary>
    public void ApplyTo(SceneEnvironment environment, Texture skybox)
    {
        environment.SkyboxAsset = Skybox;
        environment.Skybox = skybox;
        environment.SkyboxStrength = SkyboxStrength;
        environment.HighDynamicRange = HighDynamicRange;
        environment.Exposure = Exposure;
        environment.Glow = Glow;
    }

    private bool IsDefault => string.IsNullOrEmpty(Skybox) && SkyboxStrength == 1 && !HighDynamicRange && Exposure == 0
                              && Glow == SceneEnvironment.DefaultGlow;
}
