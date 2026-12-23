using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Managers;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;

namespace Adamantium.Engine.Scenes;

// Copies of prefabs: which entity is the root of one, those whose prefab did not load, and those made anew in place as
// their prefab changes.
public sealed partial class SceneBuilder
{
    /// <summary>Makes the copies whose roots are <paramref name="copies"/>, all standing in the target, what
    /// <paramref name="prefab"/> has now, each keeping what it has otherwise - or what <paramref name="edit"/> leaves of
    /// that. The entities stay the same; what the prefab gained is made, what it lost is taken out. The prefab's models are
    /// loaded already (<see cref="LoadModelsAsync(Prefab)"/>). On the world's thread, between its frames.</summary>
    public void Remake(IReadOnlyCollection<Entity> copies, Prefab prefab, IReadOnlyDictionary<string, SceneData> models,
        Action<ScenePrefab> edit = null)
    {
        ArgumentNullException.ThrowIfNull(copies);
        ArgumentNullException.ThrowIfNull(prefab);
        ArgumentNullException.ThrowIfNull(models);

        var code = world.Satellites.Get<IWorldCode>();
        var scene = SceneCapture.Capture(target);
        var before = scene.Entries().ToDictionary(entry => entry.Uid, Placed.Of);
        scene.Fold(code);
        var remade = new List<ScenePrefab>();
        var going = new HashSet<UInt128>();
        foreach (var copy in scene.Prefabs.ToArray())
        {
            if (copy.Source is not { } former || !copies.Any(entity => entity.Uid == copy.Uid))
                continue;

            going.UnionWith(before.Keys.Where(id => former.Holds(id, copy.Uid)));
            edit?.Invoke(copy);
            copy.Asset = prefab.Asset;
            prefab.PutInto(scene, copy);
            remade.Add(copy);
        }

        var standing = new Dictionary<UInt128, Entity>();
        foreach (var entity in StandingIn(target))
            standing.TryAdd(entity.Uid, entity);

        var arriving = new SceneFile();
        var staying = new List<ScenePlacement>();
        foreach (var entry in scene.Entries().Where(entry => remade.Exists(copy => prefab.Holds(entry.Uid, copy.Uid))))
        {
            going.Remove(entry.Uid);
            if (standing.ContainsKey(entry.Uid))
                staying.Add(entry);
            else
                arriving.Add(entry);
        }

        var arrivingIds = arriving.Entries().Select(entry => entry.Uid).ToHashSet();
        arriving.Components.AddRange(scene.Components.FindAll(component => arrivingIds.Contains(component.On)));
        arriving.Prefabs.AddRange(scene.Prefabs.FindAll(copy => arrivingIds.Contains(copy.Uid)));
        PutInWorld(Make(arriving, models, standing));

        var parts = PartsOf(scene, standing);
        var components = scene.Components.ToLookup(component => component.On);
        var problems = new List<GameComponentProblem>(Problems);
        foreach (var entry in staying)
        {
            var entity = standing[entry.Uid];
            PutOn(entity, entry, before.GetValueOrDefault(entry.Uid), standing);
            ApplyJoints(entity, entry, standing);
            ApplyComponents(entity,
                [.. components[entry.Uid].Select(each => each.Ids?.Translate(each, parts) ?? each)], code, problems);
        }

        Problems = problems;
        foreach (var id in going)
        {
            if (standing.TryGetValue(id, out var entity))
                world.EntityManager.RemoveEntity(entity);
        }

        foreach (var copy in remade)
            Relink(standing[copy.Uid], prefab);

        foreach (var inner in scene.Prefabs)
        {
            if (inner.Source != null && remade.Exists(copy => copy.Uid != inner.Uid && prefab.Holds(inner.Uid, copy.Uid))
                                     && standing.TryGetValue(inner.Uid, out var entity))
                Relink(entity, inner.Source);
        }
    }

    /// <summary>A new copy of <paramref name="prefab"/> in no world yet, to be placed and then added to one; its models are
    /// loaded already. On the world's thread.</summary>
    public Entity MakeApart(Prefab prefab, IReadOnlyDictionary<string, SceneData> models)
    {
        ArgumentNullException.ThrowIfNull(prefab);
        ArgumentNullException.ThrowIfNull(models);
        return MakeApart(prefab, models, UidGenerator.Generate(), null);
    }

    /// <summary>What <paramref name="copy"/> of a prefab would be with nothing of its own: entities with the ids of the
    /// copy's, in no world, to compare with; its models have no parts. On the world's thread.</summary>
    /// <returns>The root; null for an entity that is no copy, or whose prefab did not load.</returns>
    public Entity MakeOriginal(Entity copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        if (copy.GetComponent<PrefabCopy>()?.Prefab is not { } prefab)
            return null;

        var standing = new Dictionary<UInt128, Entity>();
        var stack = new Stack<Entity>([copy]);
        while (stack.TryPop(out var entity))
        {
            standing.TryAdd(entity.Uid, entity);
            foreach (var part in entity.Dependencies)
                stack.Push(part);
        }

        return MakeApart(prefab, new Dictionary<string, SceneData>(), copy.Uid, standing);
    }

    private Entity MakeApart(Prefab prefab, IReadOnlyDictionary<string, SceneData> models, UInt128 uid,
        Dictionary<UInt128, Entity> beside)
    {
        var root = prefab.File.Entries().First(entry => entry.Uid == prefab.Root);
        var copy = new ScenePrefab
        {
            Uid = uid, Name = root.Name, Asset = prefab.Asset, Rotation = root.Rotation, IsEnabled = root.IsEnabled
        };
        var scene = new SceneFile();
        scene.Prefabs.Add(copy);
        prefab.PutInto(scene, copy);
        return Make(scene, models, [], beside).First(entity => entity.Uid == uid);
    }

    /// <summary>The models <paramref name="prefab"/> has, as <see cref="LoadModelsAsync(SceneFile)"/> gives a scene's.
    /// </summary>
    public System.Threading.Tasks.Task<IReadOnlyDictionary<string, SceneData>> LoadModelsAsync(Prefab prefab)
    {
        ArgumentNullException.ThrowIfNull(prefab);
        return LoadModelsAsync(prefab.File);
    }

    private static void Relink(Entity entity, Prefab prefab)
    {
        if (entity.GetComponent<PrefabCopy>() is { } link)
        {
            if (link.Prefab == prefab)
                return;

            entity.RemoveComponent(link);
        }

        entity.AddComponent(new PrefabCopy(prefab));
    }

    // The entry put on the entity; one placed as it was stays where it stands, however the entry says it.
    private void PutOn(Entity entity, ScenePlacement entry, Placed before, Dictionary<UInt128, Entity> standing)
    {
        var stood = entity.Transform.State;
        var now = Placed.Of(entry);
        Apply(entity, entry);
        entity.Name = entry.Name;
        if (now == before)
        {
            if (entity.Transform.State != stood)
                entity.Transform.State = stood;
        }
        else if (now.Parent != before.Parent && entry.Parent is { } parent && standing.TryGetValue(parent, out var owner)
                 && !IsWithin(owner, entity))
        {
            world.EntityManager.SetOwner(entity, owner);
        }
    }

    private readonly record struct Placed(UInt128? Parent, Vector3<double> Position, Quaternion<double> Rotation,
        Vector3F Scale)
    {
        public static Placed Of(ScenePlacement entry) => new(entry.Parent, entry.Position, entry.Rotation, entry switch
        {
            SceneModel model => model.Scale,
            SceneShape shape => shape.Scale,
            _ => Vector3F.One
        });
    }

    // The parts of the scene's models, made already, that values of its components may name.
    private static Dictionary<UInt128, IReadOnlyList<string>> PartsOf(SceneFile scene, Dictionary<UInt128, Entity> byId)
    {
        var parts = new Dictionary<UInt128, IReadOnlyList<string>>();
        if (!scene.Components.Exists(component => component.Ids != null))
            return parts;

        foreach (var model in scene.Models)
        {
            if (byId.TryGetValue(model.Uid, out var entity))
                parts[model.Uid] = IdMap.PartsOf(entity);
        }

        return parts;
    }

    // An entity is the root of one copy: of the outer prefab, whose own root may be a copy of another.
    private static void LinkToPrefabs(SceneFile scene, Dictionary<UInt128, Entity> byId)
    {
        foreach (var copy in scene.Prefabs)
        {
            if (copy.IsWhole && byId.TryGetValue(copy.Uid, out var entity) && !entity.ContainsComponent<PrefabCopy>())
                entity.AddComponent(copy.Source != null ? new PrefabCopy(copy.Source) : PrefabCopy.OfMissing(copy, null));
        }
    }

    private static Entity MakeMissing(ScenePrefab copy, SceneFile held)
    {
        var entity = new Entity(null, copy.Name, copy.Uid) { IconKey = EntityIconKeys.Entity };
        Place(entity, copy);
        entity.AddComponent(PrefabCopy.OfMissing(copy, held));
        return entity;
    }

    // What stands in, or is on, an entry a copy of a prefab not loaded would have had: taken out of the scene, kept as it
    // was read. Null for none.
    private static SceneFile TakeHeldByMissing(SceneFile scene, Dictionary<UInt128, Entity> byId)
    {
        if (!scene.Prefabs.Exists(copy => !copy.IsWhole))
            return null;

        var known = scene.Entries().Concat(scene.Prefabs).Select(entry => entry.Uid).Concat(byId.Keys).ToHashSet();
        var held = new SceneFile();
        var taken = new HashSet<object>(ReferenceEqualityComparer.Instance);
        bool found;
        do
        {
            found = false;
            foreach (var entry in scene.Entries().Concat(scene.Prefabs.Where(copy => copy.IsWhole)))
            {
                if (entry.Parent is { } parent && !known.Contains(parent) && taken.Add(entry))
                {
                    held.Add(entry);
                    known.Remove(entry.Uid);
                    found = true;
                }
            }
        } while (found);

        foreach (var component in scene.Components)
        {
            if (!known.Contains(component.On) && taken.Add(component))
                held.Components.Add(component);
        }

        scene.Remove(taken);
        return taken.Count > 0 ? held : null;
    }
}
