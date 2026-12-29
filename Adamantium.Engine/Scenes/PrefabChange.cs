using System;
using System.ComponentModel;
using System.Xml;
using System.Xml.Serialization;

namespace Adamantium.Engine.Scenes;

/// <summary>A setting a copy of a prefab has otherwise than the prefab, by where the prefab's file writes it: one
/// attribute (<see cref="Name"/>), or all the elements of one name (<see cref="Part"/>) where their number differs.
/// </summary>
public sealed class PrefabChange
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

    /// <summary>The type of the component on the entry whose setting it is; null for the entry's own.</summary>
    [XmlAttribute]
    public string Type { get; set; }

    /// <summary>The element under the entry's the setting is of, "Chassis/Axle[1]"; null for the entry's.</summary>
    [XmlAttribute]
    public string At { get; set; }

    /// <summary>The attribute's name.</summary>
    [XmlAttribute]
    public string Name { get; set; }

    /// <summary>The attribute's value; null for one this copy does not write.</summary>
    [XmlAttribute]
    public string Value { get; set; }

    /// <summary>The name of the elements <see cref="Elements"/> take the place of.</summary>
    [XmlAttribute]
    public string Part { get; set; }

    [XmlAnyElement]
    public XmlElement[] Elements { get; set; }
}
