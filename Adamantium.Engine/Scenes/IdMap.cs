using System;
using System.Collections.Generic;
using System.Text;
using Adamantium.ECS;

namespace Adamantium.Engine.Scenes;

/// <summary>The ids entries had and the ones their copies have: what a component's settings refer to by id - an entry,
/// or a part of a model, whose id follows the model's - is found in the copy by it, and back.</summary>
internal sealed class IdMap
{
    private const int IdLength = 32;

    // In order: of two that became the same, the first is what it was.
    private readonly List<KeyValuePair<UInt128, UInt128>> ordered = [];
    private readonly Dictionary<UInt128, UInt128> copies = [];

    /// <summary>The map every id moves by from what stands under <paramref name="root"/> to what stands under
    /// <paramref name="copy"/>, for <paramref name="ids"/>: the same each time, so a copy's entries keep theirs.</summary>
    public static IdMap Move(IEnumerable<UInt128> ids, UInt128 root, UInt128 copy)
    {
        var map = new IdMap();
        foreach (var id in ids)
            map.Add(id, id ^ root ^ copy);

        return map;
    }

    public void Add(UInt128 id, UInt128 copy)
    {
        if (copies.TryAdd(id, copy))
            ordered.Add(new(id, copy));
    }

    /// <summary>The id the copy of <paramref name="id"/> has; the same for one of no entry.</summary>
    public UInt128 Of(UInt128 id) => copies.GetValueOrDefault(id, id);

    public bool Has(UInt128 id) => copies.ContainsKey(id);

    /// <summary>This map and then <paramref name="next"/> as one, with what only <paramref name="next"/> has.</summary>
    public IdMap Then(IdMap next)
    {
        var both = new IdMap();
        foreach (var (id, copy) in ordered)
            both.Add(id, next.Of(copy));

        foreach (var (id, copy) in next.ordered)
            both.Add(id, copy);

        return both;
    }

    /// <summary>The map from the copies to what they were.</summary>
    public IdMap Back()
    {
        var back = new IdMap();
        foreach (var (id, copy) in ordered)
            back.Add(copy, id);

        return back;
    }

    /// <summary><paramref name="entry"/> with the ids its values name put into the copies'; the parts of the models among
    /// the copies are <paramref name="parts"/>, by the ids the models have now.</summary>
    public SceneComponent Translate(SceneComponent entry, IReadOnlyDictionary<UInt128, IReadOnlyList<string>> parts)
    {
        Dictionary<UInt128, UInt128> copiedParts = null;
        var made = new SceneComponent { On = entry.On, Type = entry.Type };
        foreach (var value in entry.Values)
            made.Values.Add(value with { Text = Translate(value.Text, CopyOf) });

        return made;

        UInt128 CopyOf(UInt128 id)
        {
            if (copies.TryGetValue(id, out var copy))
                return copy;

            copiedParts ??= CopyParts(parts);
            return copiedParts.GetValueOrDefault(id, id);
        }
    }

    /// <summary>The paths of every part of <paramref name="model"/>.</summary>
    public static IReadOnlyList<string> PartsOf(Entity model)
    {
        var paths = new List<string>();
        AddParts(model, string.Empty, paths);
        return paths;
    }

    // The models are known by the ids they have now: the map's own or its copies', whichever way it goes.
    private Dictionary<UInt128, UInt128> CopyParts(IReadOnlyDictionary<UInt128, IReadOnlyList<string>> parts)
    {
        var made = new Dictionary<UInt128, UInt128>();
        foreach (var (id, copy) in ordered)
        {
            if (!parts.TryGetValue(copy, out var paths) && !parts.TryGetValue(id, out paths))
                continue;

            foreach (var path in paths)
                made.TryAdd(ModelPartPath.UidOf(id, path), ModelPartPath.UidOf(copy, path));
        }

        return made;
    }

    private static void AddParts(Entity under, string path, List<string> paths)
    {
        var met = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var part in under.Dependencies)
        {
            var name = part.Name ?? string.Empty;
            var count = met.GetValueOrDefault(name);
            met[name] = count + 1;
            var partPath = ModelPartPath.Child(path, name, count);
            paths.Add(partPath);
            AddParts(part, partPath, paths);
        }
    }

    // An id is written as 32 hexadecimal digits with no letter or digit beside them.
    private static string Translate(string text, Func<UInt128, UInt128> copyOf)
    {
        if (text == null || text.Length < IdLength)
            return text;

        StringBuilder made = null;
        var copied = 0;
        for (var i = 0; i < text.Length;)
        {
            var end = i;
            while (end < text.Length && char.IsAsciiHexDigit(text[end]))
                end++;

            if (end - i == IdLength && (i == 0 || !char.IsLetterOrDigit(text[i - 1]))
                                    && (end == text.Length || !char.IsLetterOrDigit(text[end])))
            {
                var id = SceneText.ParseId(text[i..end]);
                var copy = copyOf(id);
                if (copy != id)
                {
                    made ??= new StringBuilder(text.Length);
                    made.Append(text, copied, i - copied).Append(SceneText.Format(copy));
                    copied = end;
                }
            }

            i = Math.Max(end, i + 1);
        }

        return made == null ? text : made.Append(text, copied, text.Length - copied).ToString();
    }
}
