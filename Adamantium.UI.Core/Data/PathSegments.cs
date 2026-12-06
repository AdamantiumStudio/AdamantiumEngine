using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Adamantium.MVVM;

namespace Adamantium.UI.Core.Data;

/// <summary>The steps of a binding path: a member's name, or an index into what the step before it read - <c>Hours[0]</c>
/// is the step <c>Hours</c> and then the step <c>[0]</c>. Every reader of a path walks it through here, so a binding, a
/// grid's column and a tree's children all understand the same paths.</summary>
internal static class PathSegments
{
    /// <summary>What a collection says in <c>PropertyChanged</c> when its items change, as WPF's collections name it.</summary>
    public const string ItemsChanged = "Item[]";

    // How well a text fits a parameter: a whole number to an int first, then a type it converts to, then a string, then
    // an object - so [5] goes to this[int] before this[string], and [Red] to this[Color] before this[string].
    private const int FitsInt = 4;
    private const int FitsConverted = 3;
    private const int FitsString = 2;
    private const int FitsObject = 1;

    // By type, weakly, so a type of code loaded to be unloaded again is not held here: the accessor of each index written
    // in a path - a grid reads its column's on every row - and the type's indexers, its own and its interfaces'.
    private static readonly ConditionalWeakTable<Type, ConcurrentDictionary<string, PropertyAccessor>> _indexes = new();
    private static readonly ConditionalWeakTable<Type, PropertyInfo[]> _ownIndexers = new();
    private static readonly ConditionalWeakTable<Type, PropertyInfo[]> _interfaceIndexers = new();

    /// <summary>The path's steps; an index stays a step of its own, brackets included. A name left empty - <c>A..B</c>,
    /// <c>Parts[0].</c>, <c>Parts[0]Mass</c> - stays an empty step, which no type has, so the path is reported as broken
    /// there.</summary>
    public static string[] Split(string path)
    {
        if (path.IndexOf('[') < 0)
        {
            return path.Split('.');
        }

        var segments = new List<string>();
        var start = 0;
        var afterIndex = false;
        for (var i = 0; i < path.Length; i++)
        {
            if (path[i] == '.')
            {
                // Right after an index the dot starts the next name: "Parts[0].Mass" has no empty name in it.
                if (i > start || !afterIndex)
                {
                    segments.Add(path.Substring(start, i - start));
                }

                start = i + 1;
                afterIndex = false;
            }
            else if (path[i] == '[')
            {
                if (i > start)
                {
                    segments.Add(path.Substring(start, i - start));
                }

                var close = path.IndexOf(']', i);
                if (close < 0)
                {
                    // Left open: the rest is one step no type has, and the binding says so like any missing member.
                    segments.Add(path.Substring(i));
                    return segments.ToArray();
                }

                segments.Add(path.Substring(i, close - i + 1));
                if (close + 1 < path.Length && path[close + 1] is not ('.' or '['))
                {
                    segments.Add(string.Empty);
                }

                i = close;
                start = close + 1;
                afterIndex = true;
            }
        }

        if (start < path.Length || !afterIndex)
        {
            segments.Add(path.Substring(start));
        }

        return segments.ToArray();
    }

    /// <summary>The record's own member a path is, when it is nothing more (<c>HasKids</c>) - what a tree follows by the
    /// record's PropertyChanged; null for an empty path, an index or a path that goes further.</summary>
    public static string RecordMember(string path) =>
        !string.IsNullOrEmpty(path) && Split(path) is [var only] && only.Length > 0 && !IsIndex(only) ? only : null;

    /// <summary>Whether the step is an index, <c>[0]</c> or <c>[key]</c>; a bracket left open is not one.</summary>
    public static bool IsIndex(string segment) => segment is ['[', _, .., ']'];

    /// <summary>Whether a change a source announced under <paramref name="propertyName"/> may have changed the step: its own
    /// name, any change at all, or the items of a collection for an index.</summary>
    public static bool IsChangedBy(string segment, string propertyName) =>
        string.IsNullOrEmpty(propertyName) || propertyName == segment || (propertyName == ItemsChanged && IsIndex(segment));

    /// <summary>How the step is read and written on a <paramref name="type"/>; null when it has no such member or index.</summary>
    public static PropertyAccessor Find(Type type, string segment) =>
        IsIndex(segment)
            ? _indexes.GetValue(type, static _ => new ConcurrentDictionary<string, PropertyAccessor>())
                .GetOrAdd(segment, static (step, owner) => Indexer(owner, step), type)
            : PropertyAccessors.Find(type, segment);

    /// <summary>The step read off <paramref name="target"/>; null when the target is null, has no such step, or has one
    /// that cannot be read.</summary>
    public static object GetValue(object target, string segment) =>
        target != null && Find(target.GetType(), segment) is { CanRead: true } accessor ? accessor.GetValue(target) : null;

    // The keys are parted by commas, as WPF parts them. An index past the end, or a key the dictionary does not hold,
    // reads as nothing - as a member that is not set yet does - rather than throwing out of a binding.
    private static PropertyAccessor Indexer(Type type, string segment)
    {
        var texts = segment.Substring(1, segment.Length - 2).Split(',');
        for (var i = 0; i < texts.Length; i++)
        {
            texts[i] = texts[i].Trim();
        }

        return type.IsArray ? ArrayElement(type, segment, texts) : IndexerCall(type, segment, texts);
    }

    // [2] of a list of one dimension, [1,2] of a grid of two: one whole number for each dimension.
    private static PropertyAccessor ArrayElement(Type type, string segment, string[] texts)
    {
        if (texts.Length != type.GetArrayRank())
        {
            return null;
        }

        var at = new int[texts.Length];
        for (var i = 0; i < texts.Length; i++)
        {
            if (!int.TryParse(texts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out at[i]))
            {
                return null;
            }
        }

        return new PropertyAccessor(segment, type.GetElementType(),
            target => Within((Array)target, at) ? ((Array)target).GetValue(at) : null,
            (target, value) => ((Array)target).SetValue(value, at));
    }

    // Between each dimension's own bounds: an array made with Array.CreateInstance may start at 1.
    private static bool Within(Array array, int[] at)
    {
        for (var i = 0; i < at.Length; i++)
        {
            if (at[i] < array.GetLowerBound(i) || at[i] > array.GetUpperBound(i))
            {
                return false;
            }
        }

        return true;
    }

    private static PropertyAccessor IndexerCall(Type type, string segment, string[] texts)
    {
        // The type's own indexers first; one it has only through an interface - an explicit one - when none of its own
        // takes the texts. Such a one is only read: its setter is the interface's, and a read-only type answers it by
        // throwing.
        var own = _ownIndexers.GetValue(type, static owner => OwnIndexers(owner));
        var indexer = Pick(own, texts, untypedObject: true, out var arguments);
        var throughInterface = indexer == null;
        if (throughInterface)
        {
            // IDictionary's this[object] beside the type's own typed indexer would take a misspelled key and read
            // nothing, where the typed one says the key is wrong.
            indexer = Pick(_interfaceIndexers.GetValue(type, static owner => InterfaceIndexers(owner)), texts,
                untypedObject: !HasTyped(own, texts.Length), out arguments);
        }

        if (indexer == null)
        {
            return null;
        }

        // A dictionary is asked whether it holds the key, a list told by its length where the index ends - instead of
        // throwing on each read of an empty one. Only a list's own indexer is a position: KeyedCollection<int, T>'s
        // this[TKey] is a key its Count says nothing about.
        var holds = arguments.Length == 1
            ? type.GetMethod("ContainsKey", BindingFlags.Public | BindingFlags.Instance, [indexer.GetIndexParameters()[0].ParameterType])
            : null;
        var length = holds == null && arguments is [int] && IsPositional(type, indexer)
            ? PropertyAccessors.Find(type, "Count")
            : null;
        var number = arguments is [int position] ? position : 0;
        Action<object, object> set = !throughInterface && indexer.SetMethod is { IsPublic: true }
            ? (target, value) => indexer.SetValue(target, value, arguments)
            : null;

        return new PropertyAccessor(segment, indexer.PropertyType, target =>
        {
            try
            {
                if (holds != null ? holds.Invoke(target, arguments) is not true
                    : length != null && (number < 0 || length.GetValue(target) is int size && number >= size))
                {
                    return null;
                }

                return indexer.GetValue(target, arguments);
            }
            catch (TargetInvocationException exception) when (exception.InnerException is IndexOutOfRangeException
                                                              or ArgumentOutOfRangeException or KeyNotFoundException)
            {
                // A type that says nothing of its length or keys - a string, a keyed collection: nothing there.
                return null;
            }
        }, set);
    }

    // The indexer whose parameters the texts fit best, by the Fits ranks; of two that fit alike, the derived type's - the
    // one C# calls - else the first.
    private static PropertyInfo Pick(PropertyInfo[] indexers, string[] texts, bool untypedObject, out object[] bestArguments)
    {
        PropertyInfo best = null;
        bestArguments = null;
        var bestScore = 0;
        foreach (var indexer in indexers)
        {
            var parameters = indexer.GetIndexParameters();
            if (parameters.Length != texts.Length || indexer.GetMethod is not { IsPublic: true })
            {
                continue;
            }

            var arguments = new object[texts.Length];
            var score = 0;
            for (var i = 0; i < texts.Length && score >= 0; i++)
            {
                var fit = Fit(texts[i], parameters[i].ParameterType, untypedObject, out arguments[i]);
                score = fit == 0 ? -1 : score + fit;
            }

            if (score > bestScore
                || (score == bestScore && score > 0 && best.DeclaringType != indexer.DeclaringType
                    && best.DeclaringType.IsAssignableFrom(indexer.DeclaringType)))
            {
                best = indexer;
                bestArguments = arguments;
                bestScore = score;
            }
        }

        return best;
    }

    // How well a text fits a parameter, and the value it gives it; 0 when it does not fit at all.
    private static int Fit(string text, Type wanted, bool untypedObject, out object value)
    {
        value = text;
        if (wanted == typeof(string))
        {
            return FitsString;
        }

        if (wanted == typeof(object))
        {
            return untypedObject ? FitsObject : 0;
        }

        if (wanted == typeof(int))
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            {
                return 0;
            }

            value = number;
            return FitsInt;
        }

        return TryConvert(text, wanted, out value) ? FitsConverted : 0;
    }

    private static bool HasTyped(PropertyInfo[] own, int count) =>
        Array.Exists(own, property => property.GetIndexParameters() is var parameters && parameters.Length == count
                                      && Array.TrueForAll(parameters, parameter => parameter.ParameterType != typeof(object)));

    // Whether the indexer is the type's list indexer - what it gives as IList, IList<T> or IReadOnlyList<T>, or that
    // interface's own, reached through it.
    private static bool IsPositional(Type type, PropertyInfo indexer)
    {
        var getter = indexer.GetMethod;
        foreach (var face in type.GetInterfaces())
        {
            var list = face == typeof(System.Collections.IList)
                       || (face.IsGenericType && face.GetGenericTypeDefinition() is var definition
                           && (definition == typeof(IList<>) || definition == typeof(IReadOnlyList<>)));
            if (!list)
            {
                continue;
            }

            if (indexer.DeclaringType == face)
            {
                return true;
            }

            // An interface has no map of its own - a column's type can be one, IReadOnlyList<double> say.
            if (type.IsInterface)
            {
                continue;
            }

            // By token and module: a method inherited from a base is the same method under another reflected type.
            foreach (var target in type.GetInterfaceMap(face).TargetMethods)
            {
                if (target.MetadataToken == getter.MetadataToken && target.Module == getter.Module)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static PropertyInfo[] OwnIndexers(Type type) => IndexersOf(type.GetProperties(BindingFlags.Public | BindingFlags.Instance));

    // Read through the interface, an explicit implementation is reached too: a dictionary only as IReadOnlyDictionary.
    private static PropertyInfo[] InterfaceIndexers(Type type)
    {
        var indexers = new List<PropertyInfo>();
        foreach (var face in type.GetInterfaces())
        {
            indexers.AddRange(IndexersOf(face.GetProperties()));
        }

        return indexers.ToArray();
    }

    private static PropertyInfo[] IndexersOf(PropertyInfo[] properties) =>
        Array.FindAll(properties, property => property.GetIndexParameters().Length > 0);

    // The text as the parameter's type, written the invariant way: an enum by a name it defines, a number, or whatever
    // the type's TypeConverter makes of it. A type of code loaded to be unloaded again is not handed to TypeDescriptor,
    // which would remember it. A key is never null: no indexer is asked for a null key.
    private static bool TryConvert(string text, Type wanted, out object value)
    {
        value = null;
        var type = Nullable.GetUnderlyingType(wanted) ?? wanted;
        try
        {
            if (type.IsEnum)
            {
                return Enum.TryParse(type, text, out value)
                       && (Enum.IsDefined(type, value) || type.IsDefined(typeof(FlagsAttribute), false));
            }

            if (type.IsCollectible)
            {
                return false;
            }

            var converter = TypeDescriptor.GetConverter(type);
            if (!converter.CanConvertFrom(typeof(string)))
            {
                return false;
            }

            value = converter.ConvertFromInvariantString(text);
            return value != null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A converter may refuse the text any way it likes: this indexer simply does not take it.
            value = null;
            return false;
        }
    }
}
