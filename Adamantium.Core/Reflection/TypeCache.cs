using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace Adamantium.Core.Reflection;

/// <summary>Values by type that never keep a collectible type alive - one of code loaded to be unloaded again, such as
/// a game's built in an editor: its value goes when the type does. Other types are kept for good. Read and written from
/// any thread.</summary>
public sealed class TypeCache<TValue>
{
    // Looked into first: whether a type is collectible is a call into the runtime, which a hit does not pay for.
    private readonly ConcurrentDictionary<Type, TValue> _lasting = new();
    private readonly ConditionalWeakTable<Type, StrongBox<TValue>> _collectible = new();

    /// <summary>The value kept for <paramref name="type"/>; false when there is none.</summary>
    public bool TryGetValue(Type type, out TValue value)
    {
        if (_lasting.TryGetValue(type, out value))
            return true;

        if (!type.IsCollectible || !_collectible.TryGetValue(type, out var known))
            return false;

        value = known.Value;
        return true;
    }

    /// <summary>The value kept for <paramref name="type"/>, made by <paramref name="create"/> when there is none.</summary>
    public TValue GetOrAdd(Type type, Func<Type, TValue> create)
    {
        if (TryGetValue(type, out var known))
            return known;

        return type.IsCollectible
            ? _collectible.GetValue(type, key => new StrongBox<TValue>(create(key))).Value
            : _lasting.GetOrAdd(type, create);
    }

    /// <summary>Keeps <paramref name="value"/> for <paramref name="type"/>; false when it has one already, which stays.
    /// </summary>
    public bool TryAdd(Type type, TValue value) =>
        type.IsCollectible ? _collectible.TryAdd(type, new StrongBox<TValue>(value)) : _lasting.TryAdd(type, value);

    /// <summary>Keeps <paramref name="value"/> for <paramref name="type"/> in place of any before.</summary>
    public void Set(Type type, TValue value)
    {
        if (type.IsCollectible)
            _collectible.AddOrUpdate(type, new StrongBox<TValue>(value));
        else
            _lasting[type] = value;
    }

    /// <summary>Forgets every value.</summary>
    public void Clear()
    {
        _lasting.Clear();
        _collectible.Clear();
    }
}
