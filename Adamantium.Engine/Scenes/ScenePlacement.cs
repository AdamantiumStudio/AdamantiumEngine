using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Xml.Serialization;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Scenes;

/// <summary>Something put in a scene: its id, its name, where it stands and which way it faces, and what it stands in.
/// </summary>
public abstract class ScenePlacement
{
    /// <summary>Its id: what other entries and the patches of mods refer to it by.</summary>
    [XmlIgnore]
    public UInt128 Uid { get; set; }

    [XmlAttribute("Uid"), EditorBrowsable(EditorBrowsableState.Never)]
    public string UidText
    {
        get => SceneText.Format(Uid);
        set => Uid = SceneText.ParseId(value);
    }

    [XmlAttribute]
    public string Name { get; set; } = "";

    /// <summary>The id of what it stands in - an entry of any section; null for one standing in the scene itself.
    /// </summary>
    [XmlIgnore]
    public UInt128? Parent { get; set; }

    /// <summary>Where it stands, relative to its parent: written as exact meters, read back to the nanometer.</summary>
    [XmlIgnore]
    public WorldPosition Position { get; set; }

    /// <summary>Which way it faces, relative to its parent.</summary>
    [XmlIgnore]
    public Quaternion<double> Rotation { get; set; } = Quaternion<double>.Identity;

    [XmlAttribute("Parent"), EditorBrowsable(EditorBrowsableState.Never)]
    public string ParentText
    {
        get => Parent is { } parent ? SceneText.Format(parent) : null;
        set => Parent = string.IsNullOrEmpty(value) ? null : SceneText.ParseId(value);
    }

    [XmlAttribute("Position"), EditorBrowsable(EditorBrowsableState.Never)]
    public string PositionText
    {
        get => SceneText.Format(Position);
        set => Position = WorldPosition.Parse(value);
    }

    [XmlAttribute("Rotation"), EditorBrowsable(EditorBrowsableState.Never)]
    public string RotationText
    {
        get => SceneText.Format(Rotation);
        set => Rotation = Quaternion<double>.Parse(value);
    }

    /// <summary>Its rigid body; null for none of its own. A light's and a camera's are not read.</summary>
    [XmlElement("Body")]
    public SceneBody Body { get; set; }

    /// <summary>A shape's collider, in place of the one its template makes; null to keep that one. Read for shapes
    /// only: a model's root takes its colliders from its parts, which the model's edits keep, and a marker or a spawn
    /// point has no mesh to fit one to.</summary>
    [XmlElement("Collider")]
    public SceneCollider Collider { get; set; }

    /// <summary>Its joints, each of its own kind, holding its body to another entry's or to the world; null or empty for
    /// none. A light's and a camera's are not read.</summary>
    [XmlElement("Joint")]
    public List<SceneJoint> Joints { get; set; }

    /// <summary>Whether it works and is drawn, in the editor and in the game; written only when it does not.</summary>
    [XmlAttribute("Enabled")]
    public bool IsEnabled { get; set; } = true;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeIsEnabled() => !IsEnabled;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeParentText() => Parent.HasValue;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeRotationText() => Rotation != Quaternion<double>.Identity;
}
