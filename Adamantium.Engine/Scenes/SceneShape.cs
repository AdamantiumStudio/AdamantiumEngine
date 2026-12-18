using System.Collections.Generic;
using System.ComponentModel;
using System.Xml;
using System.Xml.Serialization;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;

namespace Adamantium.Engine.Scenes;

/// <summary>A procedural shape of a scene - a cube, a cylinder, a teapot: its recipe, not its mesh. Which shape, its
/// parameters, its color, how its alpha counts and how it is lit, where it stands, which way it faces and how big it
/// is.</summary>
public sealed class SceneShape : ScenePlacement
{
    private const float DefaultAlphaCutoff = 0.5f;
    private const float DefaultRoughness = 1;

    /// <summary>The entry's own attributes, which no parameter of the shape can be named.</summary>
    public static readonly IReadOnlyCollection<string> OwnAttributes =
        ["Uid", "Name", "Parent", "Position", "Rotation", "Enabled", "Scale", "Type", "Color", "AlphaMode", "AlphaCutoff",
            "Faces", "Lighting", "Metalness", "Roughness"];

    /// <summary>The full name of the shape's type.</summary>
    [XmlAttribute]
    public string Type { get; set; }

    [XmlIgnore]
    public Vector4F Color { get; set; } = Vector4F.One;

    /// <summary>How the alpha of <see cref="Color"/> counts: opaque, the default, ignores it.</summary>
    [XmlAttribute]
    public AlphaMode AlphaMode { get; set; }

    /// <summary>Below this alpha a masked shape is left out.</summary>
    [XmlAttribute]
    public float AlphaCutoff { get; set; } = DefaultAlphaCutoff;

    /// <summary>Which faces of the shape are drawn: both, the default.</summary>
    [XmlAttribute]
    public MaterialFaces Faces { get; set; }

    /// <summary>How the shape is lit: Blinn-Phong, the default, or physically.</summary>
    [XmlAttribute]
    public LightingModel Lighting { get; set; }

    /// <summary>How metallic the shape is, 0 to 1, when it is lit physically.</summary>
    [XmlAttribute]
    public float Metalness { get; set; }

    /// <summary>How rough the shape is, 0 to 1, when it is lit physically: fully rough, the default.</summary>
    [XmlAttribute]
    public float Roughness { get; set; } = DefaultRoughness;

    [XmlIgnore]
    public Vector3F Scale { get; set; } = Vector3F.One;

    /// <summary>The shape's parameters as text, in the order the file has them.</summary>
    [XmlIgnore]
    public List<SceneValue> Values { get; } = [];

    [XmlAttribute("Color"), EditorBrowsable(EditorBrowsableState.Never)]
    public string ColorText
    {
        get => SceneText.Format(Color);
        set => Color = Vector4F.Parse(value);
    }

    [XmlAttribute("Scale"), EditorBrowsable(EditorBrowsableState.Never)]
    public string ScaleText
    {
        get => SceneText.Format(Scale);
        set => Scale = Vector3F.Parse(value);
    }

    [XmlAnyAttribute, EditorBrowsable(EditorBrowsableState.Never)]
    public XmlAttribute[] ValueAttributes
    {
        get => SceneValues.ToAttributes(Values);
        set => SceneValues.FromAttributes(value, Values);
    }

    [XmlAnyElement, EditorBrowsable(EditorBrowsableState.Never)]
    public XmlElement[] ValueElements
    {
        get => SceneValues.ToElements(Values);
        set => SceneValues.FromElements(value, Values);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeScaleText() => Scale != Vector3F.One;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeAlphaMode() => AlphaMode != AlphaMode.Opaque;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeAlphaCutoff() => AlphaCutoff != DefaultAlphaCutoff;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeFaces() => Faces != MaterialFaces.Both;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeLighting() => Lighting != LightingModel.BlinnPhong;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeMetalness() => Metalness != 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeRoughness() => Roughness != DefaultRoughness;
}
