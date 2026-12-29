using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using Adamantium.Core;
using Adamantium.Graphics.Core;

namespace Adamantium.Engine.Scenes;

/// <summary>
/// A scene as its file (<c>.ascene</c>) holds it, in readable XML: what is put in the scene, where and which way it
/// faces - the models by their asset names, nothing more of them; what no file holds - lights, cameras, spawn points,
/// groups and empty entities, procedural shapes by their recipes, components by their type and fields - described whole.
/// Each kind has a section of its own. Every entry has an id the others and the patches of mods refer to it by; an
/// entry stands in another by that one's id, so the file stays flat however deep the scene.
/// </summary>
[XmlRoot("Scene")]
public sealed class SceneFile
{
    /// <summary>The extension of a scene file.</summary>
    public const string FileExtension = Graphics.Core.Assets.AssetFileInfo.SceneExtension;

    /// <summary>The version of the format this engine writes; a file of a later one is refused. 2 keeps components by
    /// type in <see cref="Components"/>, which a reader of 1 would drop unread, 3 copies of prefabs in
    /// <see cref="Prefabs"/>, which a reader of 2 would.</summary>
    public const int FormatVersion = 3;

    private static readonly XmlSerializer Serializer = new(typeof(SceneFile));

    /// <summary>The version the file was read in; <see cref="FormatVersion"/> for one made here. Written always as
    /// <see cref="FormatVersion"/>: what this engine writes is of its own format, whatever it read.</summary>
    [XmlIgnore]
    public int Version { get; set; } = FormatVersion;

    [XmlAttribute("Version"), EditorBrowsable(EditorBrowsableState.Never)]
    public int WrittenVersion
    {
        get => FormatVersion;
        set => Version = value;
    }

    /// <summary>The scene's own id, which it keeps across saving: the scene shown from the file is made with it. Null
    /// for a file without one - a new scene's - whose scene gets a new id.</summary>
    [XmlIgnore]
    public UInt128? Uid { get; set; }

    [XmlAttribute("Uid"), EditorBrowsable(EditorBrowsableState.Never)]
    public string UidText
    {
        get => Uid is { } uid ? SceneText.Format(uid) : null;
        set => Uid = string.IsNullOrEmpty(value) ? null : SceneText.ParseId(value);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeUidText() => Uid != null;

    /// <summary>The full name of the HUD the scene starts with, a type of the game's code; null for the game's own.
    /// </summary>
    [XmlAttribute("Hud")]
    public string Hud { get; set; }

    /// <summary>The scene's time and how its frame is brought to the screen; null for the defaults.</summary>
    [XmlElement("Environment")]
    public SceneEnvironmentEntry Environment { get; set; }

    /// <summary>The copies of prefabs, each by its prefab and what it has otherwise.</summary>
    [XmlArray("Prefabs"), XmlArrayItem("Prefab")]
    public List<ScenePrefab> Prefabs { get; set; } = [];

    [XmlArray("Models"), XmlArrayItem("Model")]
    public List<SceneModel> Models { get; set; } = [];

    [XmlArray("Lights"), XmlArrayItem("Light")]
    public List<SceneLight> Lights { get; set; } = [];

    [XmlArray("Cameras"), XmlArrayItem("Camera")]
    public List<SceneCamera> Cameras { get; set; } = [];

    [XmlArray("SpawnPoints"), XmlArrayItem("SpawnPoint")]
    public List<SceneSpawnPoint> SpawnPoints { get; set; } = [];

    [XmlArray("Markers"), XmlArrayItem("Marker")]
    public List<SceneMarker> Markers { get; set; } = [];

    [XmlArray("Shapes"), XmlArrayItem("Shape")]
    public List<SceneShape> Shapes { get; set; } = [];

    /// <summary>The components saved by their type and fields: the game's, and the engine's that no section of an entry
    /// keeps.</summary>
    [XmlArray("Components"), XmlArrayItem("Component")]
    public List<SceneComponent> Components { get; } = [];

    /// <summary>The section the components of the game's code had before <see cref="Components"/>: read into it, never
    /// written.</summary>
    [XmlArray("GameComponents"), XmlArrayItem("GameComponent"), EditorBrowsable(EditorBrowsableState.Never)]
    public List<SceneComponent> FormerGameComponents => Components;

    /// <summary>What the editor keeps of how the scene was worked on - its views' cameras, the selection - last in the
    /// file, as the editor wrote it; nothing of the engine's, which neither reads nor writes it. Null for none.</summary>
    [XmlAnyElement(EditorSection)]
    public XmlElement Editor { get; set; }

    /// <summary>The name of the <see cref="Editor"/> section's element.</summary>
    public const string EditorSection = "Editor";

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializePrefabs() => Prefabs.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeModels() => Models.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeMarkers() => Markers.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeShapes() => Shapes.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeLights() => Lights.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeCameras() => Cameras.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeSpawnPoints() => SpawnPoints.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeComponents() => Components.Count > 0;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShouldSerializeFormerGameComponents() => false;

    /// <summary>Puts every entry's body and collider on the physics layer <paramref name="from"/> on
    /// <paramref name="to"/>: the layer renamed.</summary>
    public void RenameLayer(string from, string to)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(to);
        foreach (var placement in Entries())
        {
            if (placement.Body is { } body && body.Layer == from)
                body.Layer = to;

            if (placement.Collider?.Traits is { } traits && traits.Layer == from)
                traits.Layer = to;
        }
    }

    /// <summary>Whether an entry's body or collider is on the physics layer <paramref name="layer"/>.</summary>
    public bool NamesLayer(string layer)
    {
        foreach (var placement in Entries())
        {
            if (placement.Body?.Layer == layer || placement.Collider?.Traits?.Layer == layer)
                return true;
        }

        return false;
    }

    /// <summary>The entries of every section, section by section.</summary>
    internal IEnumerable<ScenePlacement> Entries()
    {
        foreach (var model in Models)
            yield return model;
        foreach (var light in Lights)
            yield return light;
        foreach (var camera in Cameras)
            yield return camera;
        foreach (var spawnPoint in SpawnPoints)
            yield return spawnPoint;
        foreach (var marker in Markers)
            yield return marker;
        foreach (var shape in Shapes)
            yield return shape;
    }

    /// <summary>The paths of the parts of the models taken from a world, by the models' ids.</summary>
    [XmlIgnore]
    internal Dictionary<UInt128, IReadOnlyList<string>> Parts { get; } = [];

    /// <summary>Puts <paramref name="entry"/> in the section of its kind.</summary>
    internal void Add(ScenePlacement entry)
    {
        switch (entry)
        {
            case ScenePrefab prefab: Prefabs.Add(prefab); break;
            case SceneModel model: Models.Add(model); break;
            case SceneLight light: Lights.Add(light); break;
            case SceneCamera camera: Cameras.Add(camera); break;
            case SceneSpawnPoint point: SpawnPoints.Add(point); break;
            case SceneMarker marker: Markers.Add(marker); break;
            case SceneShape shape: Shapes.Add(shape); break;
        }
    }

    /// <summary>Takes out the entries and components in <paramref name="taken"/>.</summary>
    internal void Remove(HashSet<object> taken)
    {
        Prefabs.RemoveAll(taken.Contains);
        Models.RemoveAll(taken.Contains);
        Lights.RemoveAll(taken.Contains);
        Cameras.RemoveAll(taken.Contains);
        SpawnPoints.RemoveAll(taken.Contains);
        Markers.RemoveAll(taken.Contains);
        Shapes.RemoveAll(taken.Contains);
        Components.RemoveAll(taken.Contains);
    }

    /// <summary>Leaves of each copy of a prefab only what it has otherwise than the prefab (<see cref="Prefabs"/>), in
    /// place of its entries whole: for a scene taken from the world, before it is written to its file. The types of the
    /// components are found in <paramref name="code"/>. From any thread.</summary>
    /// <returns>The same scene.</returns>
    public SceneFile Fold(IWorldCode code)
    {
        // What stands in a copy of a prefab that has copies of others is told by the outer one.
        var inner = new HashSet<UInt128>();
        foreach (var copy in Prefabs)
        {
            if (copy.IsWhole && copy.Source != null)
                inner.UnionWith(copy.Source.CopiesIn(copy.Uid));
        }

        foreach (var copy in Prefabs.ToArray())
        {
            if (copy.IsWhole && copy.Source != null && !inner.Contains(copy.Uid))
                copy.Source.TakeFrom(this, copy, code);
        }

        return this;
    }

    /// <summary>The same entries under ids of their own, what names an entry of the file naming its new id.</summary>
    internal SceneFile CopyWithNewIds()
    {
        SceneFile copy;
        using (var stream = new MemoryStream())
        {
            Write(stream);
            stream.Position = 0;
            copy = Read(stream);
        }

        copy.Uid = null;
        var ids = copy.NewIds();
        copy.Rename(ids);
        // What the components' values name is put right once the models are made, whose parts they may be.
        for (var i = 0; i < copy.Components.Count; i++)
            copy.Components[i].Ids = Components[i].Ids?.Then(ids) ?? ids;

        for (var i = 0; i < copy.Prefabs.Count; i++)
            copy.Prefabs[i].Source = Prefabs[i].Source;

        return copy;
    }

    /// <summary>Gives the entries the ids <paramref name="ids"/> has for them, and what names them too; the components'
    /// values are left as they are.</summary>
    internal void Rename(IdMap ids)
    {
        foreach (var entry in Entries().Concat(Prefabs))
        {
            entry.Uid = ids.Of(entry.Uid);
            if (entry.Parent is { } parent)
                entry.Parent = ids.Of(parent);

            foreach (var joint in entry.Joints ?? [])
            {
                if (joint.Connected is { } connected)
                    joint.Connected = ids.Of(connected);
            }
        }

        foreach (var component in Components)
            component.On = ids.Of(component.On);
    }

    // What stands in a copy of a prefab keeps its place in it: its ids move with the copy's root.
    private IdMap NewIds()
    {
        var parents = new Dictionary<UInt128, UInt128?>();
        foreach (var entry in Entries().Concat(Prefabs))
            parents.TryAdd(entry.Uid, entry.Parent);

        var roots = new Dictionary<UInt128, UInt128>();
        foreach (var prefab in Prefabs)
            roots.TryAdd(prefab.Uid, UidGenerator.Generate());

        var ids = new IdMap();
        foreach (var id in parents.Keys)
        {
            UInt128? root = null;
            var steps = 0;
            for (UInt128? at = id; at is { } each && steps <= parents.Count; at = parents.GetValueOrDefault(each), steps++)
            {
                if (roots.ContainsKey(each))
                    root = each;
            }

            ids.Add(id, root is { } copied ? id ^ copied ^ roots[copied] : UidGenerator.Generate());
        }

        return ids;
    }

    /// <summary>Reads the scene file at <paramref name="path"/>.</summary>
    /// <exception cref="InvalidDataException">The file is not a scene file, or one of a later version.</exception>
    public static SceneFile Read(string path)
    {
        using var stream = File.OpenRead(path);
        try
        {
            return Read(stream);
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidDataException($"{path}: {exception.Message}", exception);
        }
    }

    /// <summary>The scene as the XML its file has.</summary>
    internal XDocument ToXml()
    {
        var document = new XDocument();
        using (var writer = document.CreateWriter())
            Serializer.Serialize(writer, this, new XmlSerializerNamespaces([XmlQualifiedName.Empty]));

        return document;
    }

    /// <summary>The scene <paramref name="document"/> holds.</summary>
    internal static SceneFile FromXml(XDocument document)
    {
        using var reader = document.CreateReader();
        return (SceneFile)Serializer.Deserialize(reader);
    }

    /// <summary>Reads a scene file from <paramref name="stream"/>.</summary>
    /// <exception cref="InvalidDataException">The stream holds no scene file, or one of a later version.</exception>
    public static SceneFile Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        // The layout between elements is the writer's, never data: read, it would pile up in the editor's section with
        // every save.
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true
        };
        SceneFile scene;
        try
        {
            using var reader = XmlReader.Create(stream, settings);
            scene = (SceneFile)Serializer.Deserialize(reader);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidDataException($"not a scene file: {exception.InnerException?.Message ?? exception.Message}",
                exception);
        }

        if (scene.Version > FormatVersion)
        {
            throw new InvalidDataException(
                $"a scene file of version {scene.Version}; this engine reads up to {FormatVersion}");
        }

        return scene;
    }

    /// <summary>Writes the scene to <paramref name="path"/>: whole or not at all - a failed write leaves the file there
    /// was.</summary>
    public void Write(string path) => AtomicFile.Write(path, Write);

    /// <summary>Writes the scene to <paramref name="stream"/>.</summary>
    public void Write(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
        using var writer = XmlWriter.Create(stream, settings);
        Serializer.Serialize(writer, this, new XmlSerializerNamespaces([XmlQualifiedName.Empty]));
    }
}
