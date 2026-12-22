using System;
using System.Text;
using System.Text.RegularExpressions;

namespace Adamantium.EffectsCompiler;

/// <summary>Turns the position a WGSL vertex shader gives from Vulkan's clip space, Y down, to WebGPU's, Y up.</summary>
internal static class WgslVertexPosition
{
    private const string Turn = "adamantiumTurnPosition";

    private static readonly Regex Entry = new(@"@vertex\s+fn\s+\w+\s*\(", RegexOptions.CultureInvariant);

    private static readonly Regex Return = new(@"\breturn\b\s*(?<value>[^;]+);", RegexOptions.CultureInvariant);

    /// <summary>The shader with the position turned over; throws when it gives none where one is looked for.</summary>
    public static string TurnOver(string wgsl)
    {
        var entry = Entry.Match(wgsl);
        if (!entry.Success)
        {
            throw new FormatException("no vertex entry point");
        }

        var arguments = FindEnd(wgsl, entry.Index + entry.Length - 1, '(', ')');
        var start = wgsl.IndexOf('{', arguments);
        var type = Regex.Match(wgsl.Substring(arguments, start - arguments), @"->\s*(?<type>\w+)\s*$");
        var name = type.Groups["type"].Value;
        var position = Regex.Match(wgsl,
            $@"struct\s+{name}\s*\{{[^}}]*?@builtin\(position\)\s+(?:@invariant\s+)?(?<name>\w+)\s*:");
        if (!type.Success || !position.Success)
        {
            throw new FormatException("the vertex entry point returns no struct with a position");
        }

        var member = position.Groups["name"].Value;
        var end = FindEnd(wgsl, start, '{', '}');
        var turned = new StringBuilder(wgsl.Length + 256);
        turned.Append(wgsl, 0, start);
        turned.Append(Return.Replace(wgsl.Substring(start, end - start), $"return {Turn}(${{value}});"));
        turned.Append(wgsl, end, wgsl.Length - end);
        turned.Append($"\nfn {Turn}(given : {name}) -> {name}\n{{\n    var turned = given;\n");
        turned.Append($"    turned.{member}.y = -turned.{member}.y;\n    return turned;\n}}\n");
        return turned.ToString();
    }

    private static int FindEnd(string text, int start, char open, char close)
    {
        var depth = 0;
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] == open)
            {
                depth++;
            }
            else if (text[i] == close && --depth == 0)
            {
                return i + 1;
            }
        }

        throw new FormatException($"'{open}' is not closed");
    }
}
