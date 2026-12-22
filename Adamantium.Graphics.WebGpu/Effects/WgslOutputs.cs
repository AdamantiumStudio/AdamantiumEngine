using System.Text.RegularExpressions;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>What a WGSL pixel shader gives: WebGPU wants the targets it leaves alone said to be left alone.</summary>
internal static partial class WgslOutputs
{
    /// <summary>How many color targets the pixel shader of <paramref name="wgsl"/> writes.</summary>
    public static int Count(string wgsl)
    {
        var entry = Entry().Match(wgsl);
        if (!entry.Success)
        {
            return 0;
        }

        var result = entry.Groups["result"].Value;
        var body = Regex.Match(wgsl, $@"struct\s+{Regex.Escape(result.Trim())}\s*\{{(?<body>[^}}]*)\}}");
        return Location().Count(body.Success ? body.Groups["body"].Value : result);
    }

    [GeneratedRegex(@"@fragment\s+fn\s+\w+\s*\([^{]*\)\s*->\s*(?<result>[^{]+)\{")]
    private static partial Regex Entry();

    [GeneratedRegex(@"@location\(\d+\)")]
    private static partial Regex Location();
}
