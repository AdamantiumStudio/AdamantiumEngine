using System;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Adamantium.Imaging;

/// <summary>How a format lays texels out in memory: in blocks of a width and height of texels and a size in bytes - one
/// texel a block for formats that are not compressed, 4×4 and the like for those that are, read from the format's
/// name.</summary>
internal static class TexelBlocks
{
    private static readonly ConcurrentDictionary<PixelFormat, (int Width, int Height, int Bytes)> Known = new();

    /// <summary>A block's width and height in texels and its size in bytes.</summary>
    public static (int Width, int Height, int Bytes) Of(PixelFormat format) => Known.GetOrAdd(format, Find);

    /// <summary>The bits a block of the format takes, or 0 for no format and for one stored in planes.</summary>
    public static int SizeInBits(PixelFormat format) =>
        !Enum.IsDefined(format) || format == PixelFormat.UNDEFINED || format.ToString().Contains("PLANE")
            ? 0
            : Of(format).Bytes * 8;

    /// <summary>The bytes a row of <paramref name="width"/> texels takes, whole blocks, and the rows of blocks
    /// <paramref name="height"/> texels make.</summary>
    public static (long RowBytes, long Rows) Rows(PixelFormat format, uint width, uint height)
    {
        var (blockWidth, blockHeight, bytes) = Of(format);
        return ((width + blockWidth - 1) / blockWidth * (long)bytes, (height + blockHeight - 1) / blockHeight);
    }

    private static (int Width, int Height, int Bytes) Find(PixelFormat format)
    {
        var name = format.ToString();
        if (name.Contains("PLANE"))
        {
            throw new NotSupportedException($"{format} keeps its texels in planes, not texel by texel.");
        }

        if (name.Contains("_BLOCK"))
        {
            if (name.StartsWith("BC1_") || name.StartsWith("BC4_") || name.StartsWith("ETC2_R8G8B8_")
                || name.StartsWith("ETC2_R8G8B8A1_") || name.StartsWith("EAC_R11_"))
            {
                return (4, 4, 8);
            }

            if (name.StartsWith("BC") || name.StartsWith("ETC2_") || name.StartsWith("EAC_"))
            {
                return (4, 4, 16);
            }

            if (name.StartsWith("ASTC_"))
            {
                var size = name.Split('_')[1].Split('x');
                return (int.Parse(size[0]), int.Parse(size[1]), 16);
            }

            if (name.StartsWith("PVRTC"))
            {
                return name.Contains("2BPP") ? (8, 4, 8) : (4, 4, 8);
            }

            throw new NotSupportedException($"The blocks of {format} are not known.");
        }

        if (name.Contains("_422_"))
        {
            return (2, 1, name.Contains("16") || name.Contains("10X6") || name.Contains("12X4") ? 8 : 4);
        }

        var bits = PackedBits(name) ?? ChannelBits(name);
        if (bits == 0 || bits % 8 != 0)
        {
            throw new NotSupportedException($"The size of {format} is not known.");
        }

        return (1, 1, bits / 8);
    }

    private static int? PackedBits(string name)
    {
        var pack = Regex.Match(name, "_([0-9]?)PACK([0-9]+)");
        if (!pack.Success)
        {
            return null;
        }

        var words = pack.Groups[1].Value.Length == 0 ? 1 : int.Parse(pack.Groups[1].Value);
        return words * int.Parse(pack.Groups[2].Value);
    }

    private static int ChannelBits(string name)
    {
        var bits = 0;
        foreach (Match channel in Regex.Matches(name.Split('_')[0], "[RGBADSXE]([0-9]+)"))
        {
            bits += int.Parse(channel.Groups[1].Value);
        }

        return name.Contains("_S8_") ? bits + 8 : bits;
    }
}
