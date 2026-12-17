using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Serialization;
using Adamantium.ECS.Components;

namespace Adamantium.Engine.Scenes;

/// <summary>A component's settings as text: one XML element, as <see cref="XmlSerializer"/> writes them.</summary>
internal static class SettingsXml
{
    /// <summary>What the element is named, whatever type the settings are.</summary>
    public const string ElementName = "Settings";

    // By type, let go with it: a game's types unload with its code.
    private static readonly ConditionalWeakTable<Type, XmlSerializer> Serializers = new();
    private static readonly XmlSerializerNamespaces NoNamespaces = new([XmlQualifiedName.Empty]);

    /// <summary><paramref name="settings"/> as settings of <paramref name="type"/> are written; an
    /// <see cref="InvalidOperationException"/> for what cannot be.</summary>
    public static string Write(ComponentSettings settings, Type type)
    {
        using var text = new StringWriter();
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true }))
            SerializerOf(type).Serialize(writer, settings, NoNamespaces);

        return text.ToString();
    }

    /// <summary>The settings of <paramref name="type"/> in <paramref name="text"/>; an
    /// <see cref="InvalidOperationException"/> for text that holds none.</summary>
    public static ComponentSettings Read(string text, Type type)
    {
        using var reader = new StringReader(text);
        return (ComponentSettings)SerializerOf(type).Deserialize(reader);
    }

    private static XmlSerializer SerializerOf(Type type) =>
        Serializers.GetValue(type, static each => new XmlSerializer(each, new XmlRootAttribute(ElementName)));
}
