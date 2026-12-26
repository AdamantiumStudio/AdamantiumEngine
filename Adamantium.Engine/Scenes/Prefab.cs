using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using Adamantium.Graphics.Core;
using Adamantium.ECS;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.Engine.Scenes;

/// <summary>
/// Something put together once - an entity with all it holds and their settings - and saved in a file of its own
/// (<c>.aprefab</c>), a scene file of one root, to be put in any scene any number of times. A scene writes of each copy
/// (<see cref="ScenePrefab"/>) only what it has otherwise, so what changes in the prefab changes in its copies. The ids of
/// a copy's entries follow from the prefab's and the copy's root, the same each time the scene is read.
/// </summary>
public sealed class Prefab
{
    /// <summary>The extension of a prefab's file.</summary>
    public const string FileExtension = AssetFileInfo.PrefabExtension;

    private readonly XDocument text;
    private readonly HashSet<UInt128> ids;

    private Prefab(string asset, SceneFile file, UInt128 root)
    {
        Asset = asset;
        File = file;
        Root = root;
        ids = file.Entries().Concat(file.Prefabs).Select(entry => entry.Uid).ToHashSet();
        text = file.ToXml();
    }

    /// <summary>Its file, by its asset name.</summary>
    public string Asset { get; }

    /// <summary>What it holds, the prefabs in it whole.</summary>
    internal SceneFile File { get; }

    /// <summary>The id of its root in <see cref="File"/>.</summary>
    internal UInt128 Root { get; }

    /// <summary>The name of its root.</summary>
    public string Name => File.Entries().First(entry => entry.Uid == Root).Name;

    /// <summary>Loads the prefab named <paramref name="asset"/>, with those it has copies of; null, logged, when it cannot
    /// be. From any thread.</summary>
    public static Task<Prefab> LoadAsync(string asset, IAssetService assets)
    {
        ArgumentException.ThrowIfNullOrEmpty(asset);
        ArgumentNullException.ThrowIfNull(assets);
        return LoadAsync(asset, assets, []);
    }

    /// <summary>What <paramref name="entity"/> of a world and all it holds is as a prefab's file: a new one's, or, for a
    /// copy of <paramref name="of"/>, that one's with all the copy has otherwise. Its copies of prefabs are whole, to be
    /// folded (<see cref="SceneFile.Fold"/>) before it is written. On the world's thread.</summary>
    public static SceneFile Capture(Entity entity, Prefab of = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var scene = SceneCapture.CaptureTree(entity);
        var top = scene.Entries().FirstOrDefault(entry => entry.Uid == entity.Uid)
                  ?? throw new ArgumentException($"{entity.Name} is nothing a scene keeps.", nameof(entity));
        if (of != null)
        {
            scene.Prefabs.RemoveAll(copy => copy.Uid == entity.Uid);
            // Its root a copy of another one in turn, it stays so.
            if (of.File.Prefabs.Find(copy => copy.Uid == of.Root) is { } inner)
            {
                scene.Prefabs.Add(new ScenePrefab
                {
                    Uid = entity.Uid, Asset = inner.Asset, IsWhole = inner.IsWhole, Source = inner.Source
                });
            }
        }

        var root = of?.Root ?? UidGenerator.Generate();
        var ids = IdMap.Move(scene.Entries().Concat(scene.Prefabs).Select(entry => entry.Uid).Distinct(), entity.Uid, root);
        for (var i = 0; i < scene.Components.Count; i++)
            scene.Components[i] = ids.Translate(scene.Components[i], scene.Parts);

        scene.Rename(ids);
        foreach (var (model, paths) in scene.Parts.ToArray())
        {
            scene.Parts.Remove(model);
            scene.Parts[ids.Of(model)] = paths;
        }

        var savedRoot = of?.File.Entries().First(entry => entry.Uid == of.Root);
        top.Parent = null;
        top.Position = Vector3<double>.Zero;
        if (savedRoot != null)
            CopyPlace(savedRoot, top);

        // The root is found by the file's own id.
        scene.Uid = root;
        return scene;
    }

    /// <summary>Whether it is made of the prefab <paramref name="asset"/>, itself or by a copy in it.</summary>
    public bool Uses(string asset) =>
        string.Equals(Asset, asset, StringComparison.Ordinal) || File.Prefabs.Exists(copy => copy.Asset == asset);

    /// <summary>Whether <paramref name="scene"/> shows its file, or that of a prefab it has a copy of: a copy of it put
    /// there would stand in itself.</summary>
    public bool IsEditedIn(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return Root == scene.Uid || File.Prefabs.Exists(copy => copy.Source?.IsEditedIn(scene) == true);
    }

    /// <summary>What <paramref name="copy"/>, the root of a copy standing in a scene, has otherwise than its prefab; null
    /// for no copy, or one whose prefab did not load. On the world's thread.</summary>
    public static ScenePrefab FindChanges(Entity copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        if (copy.GetComponent<PrefabCopy>()?.Prefab == null)
            return null;

        var scene = SceneCapture.CaptureTree(copy).Fold(copy.Scene.World.Satellites.Get<IWorldCode>());
        return scene.Prefabs.Find(each => each.Uid == copy.Uid);
    }

    /// <summary>The ids in a copy whose root is <paramref name="copyRoot"/> of the copies of other prefabs in it.</summary>
    internal IEnumerable<UInt128> CopiesIn(UInt128 copyRoot)
    {
        foreach (var inner in File.Prefabs)
        {
            if (inner.Uid != Root)
                yield return inner.Uid ^ Root ^ copyRoot;
        }
    }

    /// <summary>Whether the entry <paramref name="id"/> of a copy whose root is <paramref name="copyRoot"/> is one the
    /// prefab has.</summary>
    internal bool Holds(UInt128 id, UInt128 copyRoot) => ids.Contains(id ^ Root ^ copyRoot);

    /// <summary>Puts into <paramref name="scene"/> the prefabs its copies are of, loaded, and the entries of those written
    /// by their differences.</summary>
    internal static Task UnfoldAsync(SceneFile scene, IAssetService assets) => UnfoldAsync(scene, assets, []);

    /// <summary>Puts into <paramref name="scene"/> the entries of <paramref name="copy"/>, whole, the copy's differences
    /// put on them.</summary>
    internal void PutInto(SceneFile scene, ScenePrefab copy)
    {
        copy.Source = this;
        copy.IsWhole = true;
        var map = MapTo(copy.Uid);
        var own = scene.Entries().Select(entry => entry.Uid).ToHashSet();
        var ownComponents = scene.Components.Select(component => (component.On, component.Type)).ToHashSet();
        var document = new XDocument(text);
        var entries = EntriesOf(document);
        var components = ComponentsOf(document);
        foreach (var change in copy.Changes)
        {
            var on = change.Type == null
                ? entries.GetValueOrDefault(change.On)
                : components.GetValueOrDefault((change.On, change.Type));
            if (on == null || !PrefabDifferences.Put(on, change))
            {
                Log.Logger.Warning("Scene: {Name} changes {Setting} of its prefab {Prefab}, which has it no more; the change is left out",
                    copy.Name, change.Name ?? change.Part, Asset);
            }
        }

        var removed = copy.Removed.Where(each => each.Type == null).Select(each => each.On).ToHashSet();
        var removedComponents = copy.Removed.Where(each => each.Type != null).Select(each => (each.On, each.Type)).ToHashSet();
        foreach (var (id, element) in entries)
        {
            // What the scene has in place of the prefab's is the copy's own.
            if (own.Contains(map.Of(id)) || IsOut(id))
                element.Remove();
        }

        foreach (var ((on, type), element) in components)
        {
            if (removedComponents.Contains((on, type)) || ownComponents.Contains((map.Of(on), type)) || IsOut(on))
                element.Remove();
        }

        foreach (var inner in document.Root.Elements("Prefabs").Elements().ToList())
        {
            if (IsOut(IdOf(inner)))
                inner.Remove();
        }

        var made = SceneFile.FromXml(document);
        foreach (var component in made.Components)
        {
            var original = File.Components.Find(each => each.On == component.On && each.Type == component.Type);
            component.Ids = original?.Ids?.Then(map) ?? map;
        }

        foreach (var inner in made.Prefabs)
            inner.Source = File.Prefabs.Find(each => each.Uid == inner.Uid && each.Asset == inner.Asset)?.Source;

        made.Rename(map);
        foreach (var entry in made.Entries().Concat(made.Prefabs).ToList())
        {
            if (entry.Uid == copy.Uid)
            {
                CopyPlace(copy, entry);
                entry.Position = copy.Position;
                entry.Parent = copy.Parent;
                entry.Name = copy.Name;
            }

            scene.Add(entry);
        }

        scene.Components.AddRange(made.Components);

        // Removed itself, or standing in what was, unless the scene has something else in that one's place.
        bool IsOut(UInt128 id)
        {
            for (var steps = 0; steps <= entries.Count; steps++)
            {
                if (removed.Contains(id) && !own.Contains(map.Of(id)))
                    return true;

                if (!entries.TryGetValue(id, out var element) || element.Attribute("Parent") is not { } parent)
                    return false;

                id = SceneText.ParseId(parent.Value);
            }

            return false;
        }
    }

    /// <summary>Takes out of <paramref name="scene"/>, taken from a world, the entries of <paramref name="copy"/> the
    /// prefab has, leaving on the copy what they have otherwise.</summary>
    internal void TakeFrom(SceneFile scene, ScenePrefab copy, IWorldCode code)
    {
        copy.IsWhole = false;
        copy.Changes.Clear();
        copy.Removed.Clear();
        var map = MapTo(copy.Uid);
        var back = map.Back();
        var live = new Dictionary<UInt128, ScenePlacement>();
        foreach (var entry in scene.Entries())
            live.TryAdd(entry.Uid, entry);

        var taken = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var now = new SceneFile();
        foreach (var entry in File.Entries())
        {
            if (live.TryGetValue(map.Of(entry.Uid), out var stands) && stands.GetType() == entry.GetType())
            {
                taken.Add(stands);
                now.Add(stands);
            }
            else if (entry.Parent is not { } parent || live.ContainsKey(map.Of(parent)))
            {
                // What stood in it went with it.
                copy.Removed.Add(new PrefabRemoval { On = entry.Uid });
            }
        }

        TakeInner(scene, copy, map, taken);
        var components = TakeComponents(scene, copy, map, code, taken, now, live);
        now.Rename(back);
        if (now.Entries().FirstOrDefault(entry => entry.Uid == Root) is { } top)
        {
            CopyPlace(top, copy);
            copy.Position = top.Position;
            copy.Name = top.Name;
            copy.Parent = top.Parent is { } parent ? map.Of(parent) : null;
            var original = File.Entries().First(entry => entry.Uid == Root);
            CopyPlace(original, top);
            top.Position = original.Position;
            top.Name = original.Name;
            top.Parent = null;
        }

        scene.Remove(taken);
        FindChanges(copy, now, components);
    }

    private void TakeInner(SceneFile scene, ScenePrefab copy, IdMap map, HashSet<object> taken)
    {
        foreach (var inner in File.Prefabs)
        {
            if (inner.Uid == Root)
                continue;

            var id = map.Of(inner.Uid);
            if (scene.Prefabs.Find(each => each.Uid == id) is { } stands)
                taken.Add(stands);
            else if (!inner.IsWhole)
                copy.Removed.Add(new PrefabRemoval { On = inner.Uid });
        }
    }

    // The prefab's components as the types loaded now write them: a setting a type gained since is no difference.
    private SceneFile TakeComponents(SceneFile scene, ScenePrefab copy, IdMap map, IWorldCode code,
        HashSet<object> taken, SceneFile now, Dictionary<UInt128, ScenePlacement> live)
    {
        var standing = new Dictionary<(UInt128, string), SceneComponent>();
        foreach (var component in scene.Components)
            standing.TryAdd((component.On, component.Type), component);

        var backs = new Dictionary<IdMap, IdMap>(ReferenceEqualityComparer.Instance);
        var originals = new SceneFile();
        foreach (var component in File.Components)
        {
            var on = map.Of(component.On);
            var original = SceneComponents.Normalize(component, code);
            if (standing.TryGetValue((on, original.Type), out var stands))
            {
                var ids = component.Ids ?? map;
                if (!backs.TryGetValue(ids, out var back))
                    backs[ids] = back = (component.Ids?.Then(map) ?? map).Back();

                taken.Add(stands);
                original.Type = component.Type;
                originals.Components.Add(original);
                var translated = back.Translate(stands, scene.Parts);
                translated.Type = component.Type;
                now.Components.Add(translated);
            }
            else if (live.ContainsKey(on))
            {
                copy.Removed.Add(new PrefabRemoval { On = component.On, Type = component.Type });
            }
        }

        return originals;
    }

    private void FindChanges(ScenePrefab copy, SceneFile now, SceneFile originals)
    {
        var entries = EntriesOf(text);
        var document = now.ToXml();
        foreach (var (id, element) in EntriesOf(document))
            PrefabDifferences.Find(entries[id], element, id, null, copy.Changes);

        var components = ComponentsOf(originals.ToXml());
        foreach (var ((on, type), element) in ComponentsOf(document))
            PrefabDifferences.Find(components[(on, type)], element, on, type, copy.Changes);
    }

    private IdMap MapTo(UInt128 copyRoot) => IdMap.Move(ids, Root, copyRoot);

    private static void CopyPlace(ScenePlacement from, ScenePlacement to)
    {
        to.Rotation = from.Rotation;
        to.IsEnabled = from.IsEnabled;
    }

    private static UInt128 IdOf(XElement element) => SceneText.ParseId(element.Attribute("Uid").Value);

    private static Dictionary<UInt128, XElement> EntriesOf(XDocument document)
    {
        var entries = new Dictionary<UInt128, XElement>();
        foreach (var section in document.Root.Elements())
        {
            if (section.Name == "Prefabs" || section.Name == SceneFile.EditorSection)
                continue;

            foreach (var element in section.Elements())
            {
                if (element.Attribute("Uid") != null)
                    entries.TryAdd(IdOf(element), element);
            }
        }

        return entries;
    }

    private static Dictionary<(UInt128 On, string Type), XElement> ComponentsOf(XDocument document)
    {
        var components = new Dictionary<(UInt128, string), XElement>();
        foreach (var element in document.Root.Elements("Components").Elements())
        {
            var type = element.Attribute("Type")?.Value;
            components.TryAdd((SceneText.ParseId(element.Attribute("On").Value), type), element);
        }

        return components;
    }

    private static async Task<Prefab> LoadAsync(string asset, IAssetService assets, IReadOnlyList<string> within)
    {
        if (within.Contains(asset, StringComparer.Ordinal))
        {
            Log.Logger.Warning("The prefab {Prefab} has a copy of itself in it; that one is left out", asset);
            return null;
        }

        if (assets.Resolve(asset) is not { } path)
        {
            Log.Logger.Warning("The prefab {Prefab} was not found", asset);
            return null;
        }

        try
        {
            var file = await Task.Run(() => SceneFile.Read(path)).ConfigureAwait(false);
            await UnfoldAsync(file, assets, [.. within, asset]).ConfigureAwait(false);
            file.Editor = null;
            if (GatherUnderRoot(file) is { } root)
                return new Prefab(asset, file, root);

            Log.Logger.Warning("The prefab {Prefab} has nothing in it", asset);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or InvalidDataException or FormatException)
        {
            Log.Logger.Error(exception, "The prefab {Prefab} did not load", asset);
        }

        return null;
    }

    private static async Task UnfoldAsync(SceneFile scene, IAssetService assets, IReadOnlyList<string> within)
    {
        var loads = new Dictionary<string, Task<Prefab>>(StringComparer.Ordinal);
        foreach (var copy in scene.Prefabs)
        {
            if (copy.Source == null && !string.IsNullOrEmpty(copy.Asset) && !loads.ContainsKey(copy.Asset))
                loads[copy.Asset] = LoadAsync(copy.Asset, assets, within);
        }

        foreach (var copy in scene.Prefabs.ToArray())
        {
            var source = copy.Source;
            if (source == null && copy.Asset != null && loads.TryGetValue(copy.Asset, out var load))
                source = await load.ConfigureAwait(false);

            if (source != null && !copy.IsWhole)
                source.PutInto(scene, copy);
            else
                copy.Source = source;
        }
    }

    // A prefab has one root: the entry of the file's id, or the first standing in nothing; the others are put in it. Null
    // for a file with no entry.
    private static UInt128? GatherUnderRoot(SceneFile file)
    {
        var all = file.Entries().ToList();
        var known = all.Select(entry => entry.Uid).ToHashSet();
        var tops = all.FindAll(entry => entry.Parent is not { } parent || !known.Contains(parent));
        if ((tops.Find(entry => entry.Uid == file.Uid) ?? tops.FirstOrDefault()) is not { } root)
            return null;

        var turn = Quaternion<double>.Conjugate(root.Rotation);
        var scale = root switch { SceneModel model => model.Scale, SceneShape shape => shape.Scale, _ => Vector3F.One };
        foreach (var top in tops)
        {
            if (top == root)
                continue;

            var place = Vector3.Transform(top.Position - root.Position, turn);
            top.Position = new Vector3<double>(place.X / scale.X, place.Y / scale.Y, place.Z / scale.Z);
            top.Rotation = turn * top.Rotation;
            top.Parent = root.Uid;
        }

        root.Position = Vector3<double>.Zero;
        root.Parent = null;
        return root.Uid;
    }
}
