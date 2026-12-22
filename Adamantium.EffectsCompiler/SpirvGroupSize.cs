using System.Runtime.InteropServices;

namespace Adamantium.EffectsCompiler;

/// <summary>Reads how many threads a group of a shader is from its SPIR-V.</summary>
internal static class SpirvGroupSize
{
    private const int HeaderWords = 5;
    private const uint ExecutionMode = 16;
    private const uint LocalSize = 17;

    /// <summary>The threads across, down and deep that <paramref name="spirv"/> declares; empty when it has no groups.</summary>
    public static uint[] Read(byte[] spirv)
    {
        var words = MemoryMarshal.Cast<byte, uint>(spirv);
        for (var i = HeaderWords; i < words.Length;)
        {
            var length = (int)(words[i] >> 16);
            if (length == 0)
            {
                break;
            }

            if ((words[i] & 0xFFFF) == ExecutionMode && words[i + 2] == LocalSize)
            {
                return words.Slice(i + 3, 3).ToArray();
            }

            i += length;
        }

        return [];
    }
}
