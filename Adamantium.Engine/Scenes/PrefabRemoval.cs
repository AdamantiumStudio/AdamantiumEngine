using System;
using System.ComponentModel;
using System.Xml.Serialization;

namespace Adamantium.Engine.Scenes;

/// <summary>An entry of a prefab a copy of it does not have, or a component of one.</summary>
public sealed class PrefabRemoval
{
    /// <summary>The entry's id in the prefab's file.</summary>
    [XmlIgnore]
    public UInt128 On { get; set; }

    [XmlAttribute("On"), EditorBrowsable(EditorBrowsableState.Never)]
    public string OnText
    {
        get => SceneText.Format(On);
        set => On = SceneText.ParseId(value);
    }

    /// <summary>The type of the component removed; null for the entry itself.</summary>
    [XmlAttribute]
    public string Type { get; set; }
}
