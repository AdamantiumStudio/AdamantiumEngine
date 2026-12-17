using System.Collections.Generic;
using System.Xml;

namespace Adamantium.Engine.Scenes;

/// <summary>A component's field values as the attributes and elements of its scene entry, and back.</summary>
internal static class SceneValues
{
    public static XmlAttribute[] ToAttributes(List<SceneValue> values)
    {
        var document = new XmlDocument();
        var attributes = new List<XmlAttribute>(values.Count);
        foreach (var value in values)
        {
            if (value.IsXml) continue;

            var attribute = document.CreateAttribute(value.Name);
            attribute.Value = value.Text;
            attributes.Add(attribute);
        }

        return attributes.ToArray();
    }

    public static void FromAttributes(XmlAttribute[] attributes, List<SceneValue> values)
    {
        values.RemoveAll(value => !value.IsXml);
        if (attributes == null) return;

        foreach (var attribute in attributes)
        {
            values.Add(new SceneValue(attribute.Name, attribute.Value));
        }
    }

    /// <summary>The values that hold XML, each an element named as its field; null for none.</summary>
    public static XmlElement[] ToElements(List<SceneValue> values)
    {
        List<XmlElement> elements = null;
        foreach (var value in values)
        {
            if (!value.IsXml) continue;

            var document = new XmlDocument();
            document.LoadXml(value.Text);
            elements ??= [];
            elements.Add(Rename(document.DocumentElement, value.Name));
        }

        return elements?.ToArray();
    }

    public static void FromElements(XmlElement[] elements, List<SceneValue> values)
    {
        values.RemoveAll(value => value.IsXml);
        if (elements == null) return;

        foreach (var element in elements)
        {
            values.Add(new SceneValue(element.Name, Rename(element, SettingsXml.ElementName).OuterXml, true));
        }
    }

    private static XmlElement Rename(XmlElement element, string name)
    {
        var renamed = element.OwnerDocument.CreateElement(name);
        while (element.Attributes.Count > 0)
            renamed.Attributes.Append(element.Attributes.RemoveAt(0));

        while (element.FirstChild is { } child)
            renamed.AppendChild(child);

        return renamed;
    }
}
