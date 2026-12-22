using System;
using System.Text;
using System.Text.RegularExpressions;

namespace Adamantium.EffectsCompiler;

/// <summary>Turns the position a Metal vertex shader gives from Vulkan's clip space, Y down, to Metal's, Y up.</summary>
internal static class MetalVertexPosition
{
    private const string Turn = "adamantiumTurnPosition";

    private static readonly Regex Entry =
        new(@"\[\[vertex\]\]\s+(?<type>\w+)\s+\w+\s*\(", RegexOptions.CultureInvariant);

    private static readonly Regex Return = new(@"\breturn\b\s*(?<value>[^;]+);", RegexOptions.CultureInvariant);

    /// <summary>The shader with the position turned over, or as it is when it gives none, as one before a hull shader
    /// does; throws when the position is not where it is looked for.</summary>
    public static string TurnOver(string metal)
    {
        if (!metal.Contains("[[position"))
        {
            return metal;
        }

        var entry = Entry.Match(metal);
        if (!entry.Success)
        {
            throw new FormatException("no vertex entry point");
        }

        var type = entry.Groups["type"].Value;
        var position = Regex.Match(metal,
            $@"struct\s+{type}\s*\{{[^}}]*?\bfloat4\s+(?<name>\w+)\s*\[\[position(?:\s*,\s*invariant)?\]\]");
        if (!position.Success)
        {
            throw new FormatException("the vertex entry point returns no struct with a position");
        }

        var member = position.Groups["name"].Value;
        var arguments = Brackets.FindEnd(metal, entry.Index + entry.Length - 1, '(', ')');
        var start = metal.IndexOf('{', arguments);
        var end = Brackets.FindEnd(metal, start, '{', '}');
        var turned = new StringBuilder(metal.Length + 256);
        turned.Append(metal, 0, entry.Index);
        turned.Append($"static {type} {Turn}({type} given)\n{{\n    given.{member}.y = -given.{member}.y;\n");
        turned.Append("    return given;\n}\n");
        turned.Append(metal, entry.Index, start - entry.Index);
        turned.Append(Return.Replace(metal.Substring(start, end - start), $"return {Turn}(${{value}});"));
        turned.Append(metal, end, metal.Length - end);
        return turned.ToString();
    }
}
