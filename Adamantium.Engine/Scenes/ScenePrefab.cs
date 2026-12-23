using System.Collections.Generic;
using System.ComponentModel;
using System.Xml.Serialization;

namespace Adamantium.Engine.Scenes;

/// <summary>A copy of a prefab put in a scene: which prefab, where, which way it faces, and only what this copy has
/// otherwise than the prefab. Its <see cref="ScenePlacement.Uid"/> is the id of the copy's root.</summary>
public sealed class ScenePrefab : ScenePlacement
{
    /// <summary>The prefab's file, by its asset name.</summary>
    [XmlAttribute]
    public string Asset { get; set; }

    /// <summary>Whether the file has the copy's entries among its own, whole, not its differences here: so a scene taken
    /// from the world is until <see cref="SceneFile.Fold"/>.</summary>
    [XmlAttribute("Whole")]
    public bool IsWhole { get; set; }

    /// <summary>The settings this copy has otherwise than the prefab.</summary>
    [XmlElement("Change")]
    public List<PrefabChange> Changes { get; set; } = [];

    /// <summary>What the prefab has and this copy does not.</summary>
    [XmlElement("Removed")]
    public List<PrefabRemoval> Removed { get; set; } = [];

    /// <summary>The prefab, loaded; null when it is not.</summary>
    [XmlIgnore]
    internal Prefab Source { get; set; }

    /// <summary>Whether the copy has anything otherwise than its prefab, where it stands apart.</summary>
    [XmlIgnore]
    public bool HasChanges => Changes.Count > 0 || Removed.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeIsWhole() => IsWhole;
}
