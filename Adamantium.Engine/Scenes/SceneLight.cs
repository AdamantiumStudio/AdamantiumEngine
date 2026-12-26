using System.ComponentModel;
using System.Xml.Serialization;
using Adamantium.Graphics.Core.Models;

namespace Adamantium.Engine.Scenes;

/// <summary>A light of a scene, described whole: no file holds it.</summary>
public sealed class SceneLight : ScenePlacement
{
    [XmlAttribute]
    public LightType Type { get; set; } = LightType.Point;

    /// <summary>Whether the light itself is on; <see cref="ScenePlacement.IsEnabled"/> is its entity's.</summary>
    [XmlAttribute]
    public bool IsLightEnabled { get; set; } = true;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeIsLightEnabled() => !IsLightEnabled;

    [XmlIgnore]
    public Vector3F Color { get; set; } = Vector3F.One;

    [XmlAttribute("Color"), EditorBrowsable(EditorBrowsableState.Never)]
    public string ColorText
    {
        get => SceneText.Format(Color);
        set => Color = Vector3F.Parse(value);
    }

    [XmlAttribute]
    public float Intensity { get; set; } = 1;

    /// <summary>How far a point light or a spot reaches; 1 unless the file says, as a new light has it.</summary>
    [XmlAttribute]
    public float Range { get; set; } = 1;

    /// <summary>The angle, in degrees, of a spot's full light.</summary>
    [XmlAttribute]
    public float InnerSpotAngle { get; set; }

    /// <summary>The angle, in degrees, where a spot's light ends; 45 unless the file says, as a new light has it.
    /// </summary>
    [XmlAttribute]
    public float OuterSpotAngle { get; set; } = 45;

    [XmlAttribute]
    public bool Shadows { get; set; }

    /// <summary>The radius, in meters, of what gives a point light or a spot, which its shadows are soft by; 0.05
    /// unless the file says, as a new light has it.</summary>
    [XmlAttribute]
    public float SourceRadius { get; set; } = 0.05f;

    /// <summary>The angle, in degrees, a directional light is seen across, which its shadows are soft by; the sun's
    /// unless the file says, as a new light has it.</summary>
    [XmlAttribute]
    public float SourceAngle { get; set; } = 0.53f;
}
