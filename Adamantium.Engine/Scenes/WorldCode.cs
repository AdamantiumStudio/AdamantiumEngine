using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Loader;

namespace Adamantium.Engine.Scenes;

/// <summary>The <see cref="IWorldCode"/> of a world: the assemblies of the game and its mods given to it, in that order,
/// then those of the application itself - the default load context. An assembly of a collectible context counts only
/// while it is given, so code replaced or unloaded is not found again.</summary>
public sealed class WorldCode : IWorldCode
{
    private readonly object _lock = new();

    // What a name was found to be - a type, or none - for each base type asked about, and the former names the given
    // types claim: both for the code given now, let go when it is replaced. A scene names the same few types many times,
    // and a miss would otherwise walk every assembly of the application, and every type of the game, each time.
    private readonly Dictionary<Type, Dictionary<string, Type>> _found = [];
    private readonly Dictionary<Type, Dictionary<string, Type>> _formerNames = [];
    private IReadOnlyList<Assembly> _assemblies = [];

    /// <summary>The assemblies given, in the order they are searched.</summary>
    public IReadOnlyList<Assembly> Assemblies => _assemblies;

    /// <summary>Puts <paramref name="arriving"/> in place of <paramref name="leaving"/>; either may be empty.</summary>
    public void Replace(IReadOnlyList<Assembly> leaving, IReadOnlyList<Assembly> arriving)
    {
        ArgumentNullException.ThrowIfNull(leaving);
        ArgumentNullException.ThrowIfNull(arriving);

        lock (_lock)
        {
            var remaining = new List<Assembly>(_assemblies.Count + arriving.Count);
            foreach (var assembly in _assemblies)
            {
                if (!Contains(leaving, assembly))
                    remaining.Add(assembly);
            }

            foreach (var assembly in arriving)
            {
                if (!remaining.Contains(assembly))
                    remaining.Add(assembly);
            }

            _assemblies = remaining;
            _found.Clear();
            _formerNames.Clear();
        }
    }

    /// <summary>Whether <paramref name="assembly"/> is one of those given.</summary>
    public bool IsGiven(Assembly assembly) => Contains(_assemblies, assembly);

    /// <summary>The type named <paramref name="fullName"/> deriving from <typeparamref name="T"/> that can be made - not
    /// abstract, with a public constructor taking nothing; when no type has that name, the one of the given assemblies
    /// that says it had it (<see cref="MovedFromAttribute"/>) - unless more than one says so. Null when the code has
    /// none. What a name is found to be is remembered until the code given is replaced.</summary>
    public Type FindType<T>(string fullName)
    {
        if (string.IsNullOrEmpty(fullName))
            return null;

        lock (_lock)
        {
            if (!_found.TryGetValue(typeof(T), out var byName))
            {
                byName = new Dictionary<string, Type>(StringComparer.Ordinal);
                _found[typeof(T)] = byName;
            }

            if (!byName.TryGetValue(fullName, out var type))
            {
                type = Search<T>(fullName);
                byName[fullName] = type;
            }

            return type;
        }
    }

    private Type Search<T>(string fullName)
    {
        foreach (var assembly in _assemblies)
        {
            var type = FindMadeType<T>(assembly, fullName);
            if (type != null)
                return type;
        }

        foreach (var assembly in AssemblyLoadContext.Default.Assemblies)
        {
            if (assembly.IsCollectible)
                continue;

            var type = FindMadeType<T>(assembly, fullName);
            if (type != null)
                return type;
        }

        return FindMovedType<T>(fullName);
    }

    private Type FindMovedType<T>(string fullName)
    {
        if (!_formerNames.TryGetValue(typeof(T), out var byFormerName))
        {
            byFormerName = FormerNames<T>();
            _formerNames[typeof(T)] = byFormerName;
        }

        return byFormerName.TryGetValue(fullName, out var type) ? type : null;
    }

    // Two types claiming one former name is a mistake in the code; taking either would put the values on a guess, so the
    // name stands for none.
    private Dictionary<string, Type> FormerNames<T>()
    {
        var byFormerName = new Dictionary<string, Type>(StringComparer.Ordinal);
        foreach (var type in GetGivenTypes<T>())
        {
            foreach (var moved in type.GetCustomAttributes<MovedFromAttribute>(false))
            {
                if (string.IsNullOrEmpty(moved.FullName))
                    continue;

                byFormerName[moved.FullName] = byFormerName.ContainsKey(moved.FullName) ? null : type;
            }
        }

        return byFormerName;
    }

    /// <summary>The types deriving from <typeparamref name="T"/> that can be made, of the given assemblies alone - what
    /// the game and its mods bring.</summary>
    public IReadOnlyList<Type> GetGivenTypes<T>() => GetGivenTypes<T>(Type.EmptyTypes);

    /// <summary>The types deriving from <typeparamref name="T"/> that can be made from arguments of
    /// <paramref name="constructorParameters"/> - a public constructor taking just those - of the given assemblies
    /// alone.</summary>
    public IReadOnlyList<Type> GetGivenTypes<T>(Type[] constructorParameters) =>
        GetMadeTypes<T>(_assemblies, constructorParameters);

    /// <summary>The types of <paramref name="assemblies"/> deriving from <typeparamref name="T"/> that can be made from
    /// arguments of <paramref name="constructorParameters"/> - what a build of game code brings, asked of the build before
    /// it is given to a world.</summary>
    public static IReadOnlyList<Type> GetMadeTypes<T>(IReadOnlyList<Assembly> assemblies, Type[] constructorParameters)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        ArgumentNullException.ThrowIfNull(constructorParameters);
        var found = new List<Type>();
        foreach (var assembly in assemblies)
        {
            foreach (var type in GetLoadableTypes(assembly))
            {
                if (IsMadeType<T>(type, constructorParameters))
                    found.Add(type);
            }
        }

        return found;
    }

    private static Type FindMadeType<T>(Assembly assembly, string fullName)
    {
        var type = assembly.GetType(fullName, false);
        return type != null && IsMadeType<T>(type, Type.EmptyTypes) ? type : null;
    }

    private static bool IsMadeType<T>(Type type, Type[] constructorParameters) =>
        typeof(T).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters &&
        type.GetConstructor(constructorParameters) != null;

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return Array.FindAll(assembly.GetTypes(), type => type.IsVisible);
        }
        catch (ReflectionTypeLoadException exception)
        {
            return Array.FindAll(exception.Types, type => type != null && type.IsVisible);
        }
    }

    private static bool Contains(IReadOnlyList<Assembly> assemblies, Assembly assembly)
    {
        foreach (var each in assemblies)
        {
            if (ReferenceEquals(each, assembly))
                return true;
        }

        return false;
    }
}
