using Adamantium.ECS.Components;

namespace Adamantium.Engine.Scenes;

/// <summary>Stands on the root of a copy of a prefab and says which it is of; without it the copy's entities are the
/// scene's own. Replaced, never changed, so a thread reading it reads one whole.</summary>
public sealed class PrefabCopy : Component
{
    private PrefabCopy(string asset, Prefab prefab, ScenePrefab missing, SceneFile held)
    {
        Asset = asset;
        Prefab = prefab;
        Missing = missing;
        Held = held;
    }

    /// <summary>A copy of <paramref name="prefab"/>.</summary>
    public PrefabCopy(Prefab prefab) : this(prefab.Asset, prefab, null, null)
    {
    }

    /// <summary>The prefab's file, by its asset name.</summary>
    public string Asset { get; }

    /// <summary>The prefab; null when it did not load.</summary>
    public Prefab Prefab { get; }

    // The entry of a copy whose prefab did not load, as it was read, and the entries that stand in what it would have
    // had: written back as they are.
    internal ScenePrefab Missing { get; }

    internal SceneFile Held { get; }

    internal static PrefabCopy OfMissing(ScenePrefab entry, SceneFile held) =>
        new(entry.Asset, null, entry.IsWhole ? null : entry, held);

    /// <summary>A copied entity's ids are its own: it is no copy of the prefab.</summary>
    public override IComponent Clone() => null;
}
