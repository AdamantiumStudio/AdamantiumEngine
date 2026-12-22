using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Adamantium.EffectsCompiler;

/// <summary>Reads a texture array of no length from a buffer of texture handles: Slang writes it as Metal takes no array.</summary>
internal static class MetalTextureArrays
{
    private const string Types = """
        template<typename T> struct AdamantiumTextureSlot
        {
            T texture;
        };

        template<typename T> struct AdamantiumTextures
        {
            constant AdamantiumTextureSlot<T>* slots;

            T operator[](uint index) const thread { return slots[index].texture; }
        };


        """;

    private const string Table = "_table";

    private static readonly Regex Array =
        new(@"(?<type>\b(?:texture|depth)\w*<[^<>]*>)\s+(?<name>\w+)\[\]", RegexOptions.CultureInvariant);

    private static readonly Regex Entry =
        new(@"\[\[(?:vertex|fragment|kernel|mesh|object)\b[^\]]*\]\]\s+\w+\s+\w+\s*\(", RegexOptions.CultureInvariant);

    private static readonly Regex BufferIndex = new(@"\[\[buffer\((?<index>\d+)\)\]\]", RegexOptions.CultureInvariant);

    /// <summary>The shader reading its texture arrays of no length through buffers, each bound under the array's name.</summary>
    public static string ReadFromBuffers(string metal)
    {
        if (!Array.IsMatch(metal))
        {
            return metal;
        }

        var entry = Entry.Match(metal);
        if (!entry.Success)
        {
            throw new FormatException("no entry point");
        }

        var arguments = entry.Index + entry.Length - 1;
        var argumentsEnd = Brackets.FindEnd(metal, arguments, '(', ')');
        var start = metal.IndexOf('{', argumentsEnd);
        var end = Brackets.FindEnd(metal, start, '{', '}');
        var declared = metal.Substring(arguments, argumentsEnd - arguments);
        var body = metal.Substring(start + 1, end - start - 1);
        var next = BufferIndex.Matches(declared).Cast<Match>()
            .Select(match => int.Parse(match.Groups["index"].Value) + 1).DefaultIfEmpty(0).Max();
        var tables = new StringBuilder();
        declared = Array.Replace(declared, match =>
        {
            var (type, name) = (match.Groups["type"].Value, match.Groups["name"].Value);
            tables.Append($"\n    thread AdamantiumTextures<{type}> {name}{Table} = {{ {name} }};");
            body = Regex.Replace(body, $@"\b{name}\b", name + Table);
            return $"constant AdamantiumTextureSlot<{type}>* {name} [[buffer({next++})]]";
        });

        // The types come before the first struct that may hold an array.
        var changed = metal.Substring(0, arguments);
        changed = Array.Replace(changed, "AdamantiumTextures<${type}> ${name}");
        var types = changed.IndexOf("struct ", StringComparison.Ordinal);
        types = types < 0 ? changed.LastIndexOf("[[", StringComparison.Ordinal) : types;
        return changed.Insert(types, Types) + declared + metal.Substring(argumentsEnd, start + 1 - argumentsEnd) +
               tables + body + metal.Substring(end);
    }
}
