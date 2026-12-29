using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Adamantium.Engine.Scenes;

/// <summary>Finds what one element of a scene file has otherwise than another, and puts it on.</summary>
internal static class PrefabDifferences
{
    private const double Tolerance = 1e-6;

    /// <summary>Adds to <paramref name="changes"/> what makes <paramref name="original"/> into <paramref name="now"/>.</summary>
    public static void Find(XElement original, XElement now, UInt128 on, string type, List<PrefabChange> changes) =>
        Find(original, now, null, on, type, changes);

    /// <summary>Puts <paramref name="change"/> on <paramref name="entry"/>; false for a place it no longer has.</summary>
    public static bool Put(XElement entry, PrefabChange change)
    {
        var at = Element(entry, change.At);
        if (at == null)
            return false;

        if (change.Name != null)
        {
            at.SetAttributeValue(change.Name, change.Value);
            return true;
        }

        if (change.Part == null)
            return false;

        var replaced = at.Elements(change.Part).ToList();
        var before = replaced.Count == 0 ? null : replaced[0].PreviousNode;
        var isFirst = replaced.Count > 0 && before == null;
        replaced.Remove();
        var elements = (change.Elements ?? []).Select(element => XElement.Load(new XmlNodeReader(element))).ToArray();
        if (before != null)
            before.AddAfterSelf(elements);
        else if (isFirst)
            at.AddFirst(elements);
        else
            at.Add(elements);

        return true;
    }

    private static void Find(XElement original, XElement now, string path, UInt128 on, string type,
        List<PrefabChange> changes)
    {
        foreach (var attribute in now.Attributes())
        {
            if (original.Attribute(attribute.Name) is not { } old || !AreAlike(old.Value, attribute.Value))
                changes.Add(Attribute(attribute.Name.LocalName, attribute.Value));
        }

        foreach (var attribute in original.Attributes())
        {
            if (now.Attribute(attribute.Name) == null)
                changes.Add(Attribute(attribute.Name.LocalName, null));
        }

        var names = original.Elements().Concat(now.Elements()).Select(element => element.Name).Distinct().ToList();
        foreach (var name in names)
        {
            var were = original.Elements(name).ToList();
            var are = now.Elements(name).ToList();
            // Text in place of elements has no parts to tell apart.
            if (were.Count != are.Count || were.Exists(HasText) || are.Exists(HasText))
            {
                if (were.Count != are.Count || !were.Zip(are).All(pair => XNode.DeepEquals(pair.First, pair.Second)))
                {
                    changes.Add(new PrefabChange
                    {
                        On = on, Type = type, At = path, Part = name.LocalName, Elements = [.. are.Select(ToXml)]
                    });
                }

                continue;
            }

            for (var i = 0; i < were.Count; i++)
            {
                var segment = were.Count == 1 ? name.LocalName : $"{name.LocalName}[{i}]";
                Find(were[i], are[i], path == null ? segment : path + "/" + segment, on, type, changes);
            }
        }

        PrefabChange Attribute(string name, string value) =>
            new() { On = on, Type = type, At = path, Name = name, Value = value };
    }

    private static bool HasText(XElement element) => element.Nodes().OfType<XText>().Any();

    private static XmlElement ToXml(XElement element)
    {
        var document = new XmlDocument();
        using var reader = element.CreateReader();
        document.Load(reader);
        return document.DocumentElement;
    }

    private static XElement Element(XElement entry, string path)
    {
        var at = entry;
        foreach (var segment in (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = segment;
            var index = 0;
            var bracket = segment.IndexOf('[');
            if (bracket > 0 && !int.TryParse(segment.AsSpan(bracket + 1).TrimEnd(']'), NumberStyles.None,
                    CultureInfo.InvariantCulture, out index))
                return null;

            if (bracket > 0)
                name = segment[..bracket];

            at = at.Elements(name).ElementAtOrDefault(index);
            if (at == null)
                return null;
        }

        return at;
    }

    // Numbers gone through an entity and back may differ in their last digits.
    private static bool AreAlike(string one, string other)
    {
        if (string.Equals(one, other, StringComparison.Ordinal))
            return true;

        var ones = one.Split(',');
        var others = other.Split(',');
        if (ones.Length != others.Length)
            return false;

        for (var i = 0; i < ones.Length; i++)
        {
            if (IsPadded(ones[i]) || IsPadded(others[i])
                || !double.TryParse(ones[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
                || !double.TryParse(others[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var b)
                || !(Math.Abs(a - b) <= Tolerance * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)))))
                return false;
        }

        return true;
    }

    // "01" is a text: no number is written so.
    private static bool IsPadded(string text)
    {
        var digits = text.AsSpan().Trim().TrimStart('-');
        return digits.Length > 1 && digits[0] == '0' && char.IsAsciiDigit(digits[1]);
    }
}
