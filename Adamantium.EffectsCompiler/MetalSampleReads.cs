using System.Text.RegularExpressions;

namespace Adamantium.EffectsCompiler;

/// <summary>Gives reads of one sample of a texel the unsigned place Metal takes: Slang leaves the signed one of <c>Load</c>.</summary>
internal static class MetalSampleReads
{
    private const string ManySamples = "texture2d_ms";

    private static readonly Regex SignedRead = new(@"\.read\(\(", RegexOptions.CultureInvariant);

    /// <summary>The shader with the places of its reads unsigned.</summary>
    public static string MakeUnsigned(string metal) =>
        metal.Contains(ManySamples) ? SignedRead.Replace(metal, ".read(uint2(") : metal;
}
