using System.ComponentModel;
using System.Xml.Serialization;
using Adamantium.ECS;

namespace Adamantium.Engine.Scenes;

/// <summary>The scene's time, how its frame is brought to the screen, its ambient light, background and gravity, as its
/// file keeps them; a file without the section has the defaults.</summary>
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
    public bool HasTracedReflections { get; set; }

    [XmlAttribute]
    public float Exposure { get; set; }

    [XmlAttribute]
    public float Glow { get; set; } = SceneEnvironment.DefaultGlow;

    [XmlIgnore]
    public Vector3F AmbientColor { get; set; } = SceneEnvironment.DefaultAmbientColor;

    [XmlAttribute("AmbientColor"), EditorBrowsable(EditorBrowsableState.Never)]
    public string AmbientColorText
    {
        get => SceneText.Format(AmbientColor);
        set => AmbientColor = Vector3F.Parse(value);
    }

    [XmlAttribute]
    public float AmbientIntensity { get; set; } = SceneEnvironment.DefaultAmbientIntensity;

    [XmlIgnore]
    public Vector3F BackgroundColor { get; set; }

    [XmlAttribute("BackgroundColor"), EditorBrowsable(EditorBrowsableState.Never)]
    public string BackgroundColorText
    {
        get => SceneText.Format(BackgroundColor);
        set => BackgroundColor = Vector3F.Parse(value);
    }

    [XmlAttribute]
    public bool HasOwnGravity { get; set; }

    [XmlIgnore]
    public Vector3F Gravity { get; set; } = SceneEnvironment.DefaultGravity;

    [XmlAttribute("Gravity"), EditorBrowsable(EditorBrowsableState.Never)]
    public string GravityText
    {
        get => SceneText.Format(Gravity);
        set => Gravity = Vector3F.Parse(value);
    }

    /// <summary>The entry of <paramref name="environment"/>; null when it is as a new scene's, so the file leaves the
    /// section out.</summary>
    public static SceneEnvironmentEntry Of(SceneEnvironment environment)
    {
        var entry = new SceneEnvironmentEntry
        {
            Time = environment.Time,
            TimeSpeed = environment.TimeSpeed,
            HighDynamicRange = environment.HighDynamicRange,
            HasTracedReflections = environment.HasTracedReflections,
            Exposure = environment.Exposure,
            Glow = environment.Glow,
            AmbientColor = environment.AmbientColor,
            AmbientIntensity = environment.AmbientIntensity,
            BackgroundColor = environment.BackgroundColor,
            HasOwnGravity = environment.HasOwnGravity,
            Gravity = environment.Gravity
        };
        return entry == Default ? null : entry;
    }

    /// <summary>Gives <paramref name="environment"/> the entry's settings.</summary>
    public void ApplyTo(SceneEnvironment environment)
    {
        environment.Time = Time;
        environment.TimeSpeed = TimeSpeed;
        environment.HighDynamicRange = HighDynamicRange;
        environment.HasTracedReflections = HasTracedReflections;
        environment.Exposure = Exposure;
        environment.Glow = Glow;
        environment.AmbientColor = AmbientColor;
        environment.AmbientIntensity = AmbientIntensity;
        environment.BackgroundColor = BackgroundColor;
        environment.HasOwnGravity = HasOwnGravity;
        environment.Gravity = Gravity;
    }
}
