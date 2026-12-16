using System.Xml.Serialization;
using Adamantium.ECS;

namespace Adamantium.Engine.Scenes;

/// <summary>The scene's time and how its frame is brought to the screen, as its file keeps them; a file without the
/// section has the defaults.</summary>
public sealed record SceneEnvironmentEntry
{
    private static readonly SceneEnvironmentEntry Default = new();

    [XmlAttribute]
    public double Time { get; set; }

    [XmlAttribute]
    public double TimeSpeed { get; set; } = SceneEnvironment.DefaultTimeSpeed;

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
            Time = environment.Time,
            TimeSpeed = environment.TimeSpeed,
            HighDynamicRange = environment.HighDynamicRange,
            Exposure = environment.Exposure,
            Glow = environment.Glow
        };
        return entry == Default ? null : entry;
    }

    /// <summary>Gives <paramref name="environment"/> the entry's settings.</summary>
    public void ApplyTo(SceneEnvironment environment)
    {
        environment.Time = Time;
        environment.TimeSpeed = TimeSpeed;
        environment.HighDynamicRange = HighDynamicRange;
        environment.Exposure = Exposure;
        environment.Glow = Glow;
    }
}
