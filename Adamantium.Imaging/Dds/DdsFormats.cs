using System;
using System.Collections.Generic;
using System.Linq;

namespace Adamantium.Imaging.Dds;

/// <summary>The formats of DDS files as Vulkan formats: those of the DX10 header by their DXGI_FORMAT number, and the
/// older ones by four-character code or by their channels' bit masks (Microsoft, "DDS" and "DXGI_FORMAT").</summary>
internal static class DdsFormats
{
    private static readonly (uint Dxgi, TexelFormat Format)[] Table =
    [
        (1, TexelFormat.R32G32B32A32_SFLOAT), (2, TexelFormat.R32G32B32A32_SFLOAT), (3, TexelFormat.R32G32B32A32_UINT),
        (4, TexelFormat.R32G32B32A32_SINT), (5, TexelFormat.R32G32B32_SFLOAT), (6, TexelFormat.R32G32B32_SFLOAT),
        (7, TexelFormat.R32G32B32_UINT), (8, TexelFormat.R32G32B32_SINT), (9, TexelFormat.R16G16B16A16_UNORM),
        (10, TexelFormat.R16G16B16A16_SFLOAT), (11, TexelFormat.R16G16B16A16_UNORM), (12, TexelFormat.R16G16B16A16_UINT),
        (13, TexelFormat.R16G16B16A16_SNORM), (14, TexelFormat.R16G16B16A16_SINT), (15, TexelFormat.R32G32_SFLOAT),
        (16, TexelFormat.R32G32_SFLOAT), (17, TexelFormat.R32G32_UINT), (18, TexelFormat.R32G32_SINT),
        (23, TexelFormat.A2B10G10R10_UNORM_PACK32), (24, TexelFormat.A2B10G10R10_UNORM_PACK32),
        (25, TexelFormat.A2B10G10R10_UINT_PACK32), (26, TexelFormat.B10G11R11_UFLOAT_PACK32), (27, TexelFormat.R8G8B8A8_UNORM),
        (28, TexelFormat.R8G8B8A8_UNORM), (29, TexelFormat.R8G8B8A8_SRGB), (30, TexelFormat.R8G8B8A8_UINT),
        (31, TexelFormat.R8G8B8A8_SNORM), (32, TexelFormat.R8G8B8A8_SINT), (33, TexelFormat.R16G16_UNORM), (34, TexelFormat.R16G16_SFLOAT),
        (35, TexelFormat.R16G16_UNORM), (36, TexelFormat.R16G16_UINT), (37, TexelFormat.R16G16_SNORM), (38, TexelFormat.R16G16_SINT),
        (39, TexelFormat.R32_SFLOAT), (40, TexelFormat.R32_SFLOAT), (41, TexelFormat.R32_SFLOAT), (42, TexelFormat.R32_UINT),
        (43, TexelFormat.R32_SINT), (48, TexelFormat.R8G8_UNORM), (49, TexelFormat.R8G8_UNORM),
        (50, TexelFormat.R8G8_UINT), (51, TexelFormat.R8G8_SNORM), (52, TexelFormat.R8G8_SINT), (53, TexelFormat.R16_UNORM),
        (54, TexelFormat.R16_SFLOAT), (55, TexelFormat.R16_UNORM), (56, TexelFormat.R16_UNORM), (57, TexelFormat.R16_UINT),
        (58, TexelFormat.R16_SNORM), (59, TexelFormat.R16_SINT), (60, TexelFormat.R8_UNORM), (61, TexelFormat.R8_UNORM),
        (62, TexelFormat.R8_UINT), (63, TexelFormat.R8_SNORM), (64, TexelFormat.R8_SINT), (65, TexelFormat.A8_UNORM),
        (67, TexelFormat.E5B9G9R9_UFLOAT_PACK32), (68, TexelFormat.B8G8R8G8_422_UNORM), (69, TexelFormat.G8B8G8R8_422_UNORM), (70, TexelFormat.BC1_RGBA_UNORM_BLOCK), (71, TexelFormat.BC1_RGBA_UNORM_BLOCK),
        (72, TexelFormat.BC1_RGBA_SRGB_BLOCK), (73, TexelFormat.BC2_UNORM_BLOCK), (74, TexelFormat.BC2_UNORM_BLOCK),
        (75, TexelFormat.BC2_SRGB_BLOCK), (76, TexelFormat.BC3_UNORM_BLOCK), (77, TexelFormat.BC3_UNORM_BLOCK),
        (78, TexelFormat.BC3_SRGB_BLOCK), (79, TexelFormat.BC4_UNORM_BLOCK), (80, TexelFormat.BC4_UNORM_BLOCK),
        (81, TexelFormat.BC4_SNORM_BLOCK), (82, TexelFormat.BC5_UNORM_BLOCK), (83, TexelFormat.BC5_UNORM_BLOCK),
        (84, TexelFormat.BC5_SNORM_BLOCK), (85, TexelFormat.R5G6B5_UNORM_PACK16), (86, TexelFormat.A1R5G5B5_UNORM_PACK16),
        (87, TexelFormat.B8G8R8A8_UNORM), (88, TexelFormat.B8G8R8A8_UNORM), (90, TexelFormat.B8G8R8A8_UNORM),
        (91, TexelFormat.B8G8R8A8_SRGB), (92, TexelFormat.B8G8R8A8_UNORM), (93, TexelFormat.B8G8R8A8_SRGB),
        (94, TexelFormat.BC6H_UFLOAT_BLOCK), (95, TexelFormat.BC6H_UFLOAT_BLOCK), (96, TexelFormat.BC6H_SFLOAT_BLOCK),
        (97, TexelFormat.BC7_UNORM_BLOCK), (98, TexelFormat.BC7_UNORM_BLOCK), (99, TexelFormat.BC7_SRGB_BLOCK),
        (107, TexelFormat.G8B8G8R8_422_UNORM), (115, TexelFormat.A4R4G4B4_UNORM_PACK16), (191, TexelFormat.R4G4B4A4_UNORM_PACK16)
    ];

    private static readonly (uint Dxgi, TexelFormat Format)[] Astc = new (int Width, int Height)[]
        {
            (4, 4), (5, 4), (5, 5), (6, 5), (6, 6), (8, 5), (8, 6), (8, 8), (10, 5), (10, 6), (10, 8), (10, 10),
            (12, 10), (12, 12)
        }
        .SelectMany((block, i) => new[]
        {
            ((uint)(133 + i * 4), Enum.Parse<TexelFormat>($"ASTC_{block.Width}x{block.Height}_UNORM_BLOCK")),
            ((uint)(134 + i * 4), Enum.Parse<TexelFormat>($"ASTC_{block.Width}x{block.Height}_UNORM_BLOCK")),
            ((uint)(135 + i * 4), Enum.Parse<TexelFormat>($"ASTC_{block.Width}x{block.Height}_SRGB_BLOCK"))
        })
        .ToArray();

    private static readonly Dictionary<uint, TexelFormat> FromDxgi =
        Table.Concat(Astc).ToDictionary(entry => entry.Dxgi, entry => entry.Format);

    private static readonly Dictionary<TexelFormat, uint> ToDxgi = Written();

    private static Dictionary<TexelFormat, uint> Written()
    {
        var written = new Dictionary<TexelFormat, uint>
        {
            [TexelFormat.BC1_RGB_UNORM_BLOCK] = 71, [TexelFormat.BC1_RGB_SRGB_BLOCK] = 72
        };
        foreach (var (dxgi, vulkan) in Table.Concat(Astc))
        {
            if (dxgi is not (1 or 5 or 9 or 15 or 23 or 27 or 33 or 39 or 40 or 48 or 53 or 55 or 60 or 70 or 73 or 76
                    or 79 or 82 or 88 or 90 or 92 or 94 or 97 or 107) && (dxgi < 133 || dxgi % 4 != 1))
            {
                written.TryAdd(vulkan, dxgi);
            }
        }

        return written;
    }

    /// <summary>The Vulkan format of DXGI_FORMAT <paramref name="dxgi"/>, or undefined.</summary>
    public static TexelFormat OfDxgi(uint dxgi) => FromDxgi.GetValueOrDefault(dxgi, TexelFormat.UNDEFINED);

    /// <summary>The DXGI_FORMAT of <paramref name="format"/>, or 0.</summary>
    public static uint Dxgi(TexelFormat format) => ToDxgi.GetValueOrDefault(format);

    /// <summary>Whether DXGI_FORMAT <paramref name="dxgi"/> has its alpha left out - read as opaque.</summary>
    public static bool IgnoresAlpha(uint dxgi) => dxgi is 88 or 92 or 93;

    /// <summary>The two bytes of each 4:2:2 pair that DXGI_FORMAT <paramref name="dxgi"/> holds in the other order from
    /// its Vulkan format: R8G8_B8G8 holds R, G, B, G where B8G8R8G8_422 holds B, G, R, G; G8R8_G8B8 holds G, R, G, B
    /// where G8B8G8R8_422 holds G, B, G, R. Null for any other.</summary>
    public static (int First, int Second)? Swapped(uint dxgi) => dxgi switch
    {
        68 => (0, 2),
        69 => (1, 3),
        _ => null
    };

    /// <summary>The DXGI_FORMAT of a 4:2:2 four-character code of the older header - RGBG, GRGB, YUY2 - or 0, as
    /// Microsoft's "Legacy Formats" maps them: Direct3D 9 names a format's channels from the high bits, so its
    /// R8G8_B8G8 (RGBG) is DXGI's G8R8_G8B8 and its G8R8_G8B8 (GRGB) DXGI's R8G8_B8G8.</summary>
    public static uint DxgiOfFourCC(uint fourCC) => fourCC switch
    {
        Rgbg => 69,
        Grgb => 68,
        Yuy2 => 107,
        _ => 0
    };

    /// <summary>The Vulkan format of a four-character code of the older header (or a D3DFORMAT number in its
    /// place), or undefined.</summary>
    public static TexelFormat OfFourCC(uint fourCC) => fourCC switch
    {
        Rgbg or Grgb or Yuy2 => OfDxgi(DxgiOfFourCC(fourCC)),
        Dxt1 => TexelFormat.BC1_RGBA_UNORM_BLOCK,
        Dxt2 or Dxt3 => TexelFormat.BC2_UNORM_BLOCK,
        Dxt4 or Dxt5 => TexelFormat.BC3_UNORM_BLOCK,
        Ati1 or Bc4U => TexelFormat.BC4_UNORM_BLOCK,
        Bc4S => TexelFormat.BC4_SNORM_BLOCK,
        Ati2 or Bc5U => TexelFormat.BC5_UNORM_BLOCK,
        Bc5S => TexelFormat.BC5_SNORM_BLOCK,
        36 => TexelFormat.R16G16B16A16_UNORM,
        110 => TexelFormat.R16G16B16A16_SNORM,
        111 => TexelFormat.R16_SFLOAT,
        112 => TexelFormat.R16G16_SFLOAT,
        113 => TexelFormat.R16G16B16A16_SFLOAT,
        114 => TexelFormat.R32_SFLOAT,
        115 => TexelFormat.R32G32_SFLOAT,
        116 => TexelFormat.R32G32B32A32_SFLOAT,
        _ => TexelFormat.UNDEFINED
    };

    /// <summary>The Vulkan format of an older header's channels by their bit masks - RGB(A), luminance(-alpha),
    /// alpha alone, signed bump maps - and whether alpha it does not have is to be read as opaque; undefined for one not
    /// known. 10-10-10-2's masks are taken the other way round from what they say, as D3DX wrote them and Direct3D's
    /// loaders read them.</summary>
    public static (TexelFormat Format, bool Opaque) OfMasks(uint flags, uint bits, uint red, uint green, uint blue,
        uint alpha)
    {
        var hasAlpha = (flags & AlphaPixels) != 0;
        alpha = hasAlpha ? alpha : 0;
        if ((flags & Rgb) != 0)
        {
            return (bits, red, green, blue, alpha) switch
            {
                (32, 0xFF, 0xFF00, 0xFF0000, _) => (TexelFormat.R8G8B8A8_UNORM, alpha == 0),
                (32, 0xFF0000, 0xFF00, 0xFF, _) => (TexelFormat.B8G8R8A8_UNORM, alpha == 0),
                (32, 0x3FF, 0xFFC00, 0x3FF00000, _) => (TexelFormat.A2R10G10B10_UNORM_PACK32, alpha == 0),
                (32, 0x3FF00000, 0xFFC00, 0x3FF, _) => (TexelFormat.A2B10G10R10_UNORM_PACK32, alpha == 0),
                (32, 0xFFFF, 0xFFFF0000, 0, 0) => (TexelFormat.R16G16_UNORM, false),
                (32, 0xFFFFFFFF, 0, 0, 0) => (TexelFormat.R32_SFLOAT, false),
                (24, 0xFF0000, 0xFF00, 0xFF, 0) => (TexelFormat.B8G8R8_UNORM, false),
                (24, 0xFF, 0xFF00, 0xFF0000, 0) => (TexelFormat.R8G8B8_UNORM, false),
                (16, 0xF800, 0x7E0, 0x1F, 0) => (TexelFormat.R5G6B5_UNORM_PACK16, false),
                (16, 0x7C00, 0x3E0, 0x1F, _) => (TexelFormat.A1R5G5B5_UNORM_PACK16, alpha == 0),
                (16, 0xF00, 0xF0, 0xF, _) => (TexelFormat.A4R4G4B4_UNORM_PACK16, alpha == 0),
                _ => (TexelFormat.UNDEFINED, false)
            };
        }

        if ((flags & Luminance) != 0)
        {
            return (bits, hasAlpha) switch
            {
                (8, false) => (TexelFormat.R8_UNORM, false),
                (16, false) => (TexelFormat.R16_UNORM, false),
                (16, true) => (TexelFormat.R8G8_UNORM, false),
                _ => (TexelFormat.UNDEFINED, false)
            };
        }

        if ((flags & AlphaOnly) != 0 && bits == 8)
        {
            return (TexelFormat.R8_UNORM, false);
        }

        if ((flags & BumpDuDv) != 0)
        {
            return (bits, red, green) switch
            {
                (16, 0xFF, 0xFF00) => (TexelFormat.R8G8_SNORM, false),
                (32, 0xFF, 0xFF00) when blue == 0xFF0000 => (TexelFormat.R8G8B8A8_SNORM, false),
                (32, 0xFFFF, 0xFFFF0000) => (TexelFormat.R16G16_SNORM, false),
                _ => (TexelFormat.UNDEFINED, false)
            };
        }

        return (TexelFormat.UNDEFINED, false);
    }

    /// <summary>The <see cref="DdsPacked"/> layout of an older header's channels by their bit masks, or none.</summary>
    public static DdsPacked OfPacked(uint flags, uint bits, uint red, uint green, uint blue, uint alpha)
    {
        var hasAlpha = (flags & AlphaPixels) != 0;
        if ((flags & PaletteIndexed8) != 0)
        {
            return (bits, hasAlpha) switch
            {
                (8, false) => DdsPacked.Palette,
                (16, true) => DdsPacked.PaletteAlpha,
                _ => DdsPacked.None
            };
        }

        if ((flags & Rgb) != 0 && (red, green, blue) == (0xE0u, 0x1Cu, 0x3u))
        {
            return (bits, hasAlpha ? alpha : 0) switch
            {
                (8, 0) => DdsPacked.Rgb332,
                (16, 0xFF00) => DdsPacked.Argb8332,
                _ => DdsPacked.None
            };
        }

        return (flags & Luminance) != 0 && hasAlpha && bits == 8 && red == 0xF && alpha == 0xF0
            ? DdsPacked.LuminanceAlpha44
            : DdsPacked.None;
    }

    /// <summary>The older header's code or masks for formats it has, written so that readers of only it read the file;
    /// null for those the DX10 header carries. 10-10-10-2 with red high, which DXGI has no code for, has its masks
    /// written the other way round, as <see cref="OfMasks"/> reads them.</summary>
    public static (uint Flags, uint FourCC, uint Bits, uint Red, uint Green, uint Blue, uint Alpha)? Legacy(TexelFormat format)
        => format switch
        {
            TexelFormat.R8G8B8A8_UNORM => (Rgb | AlphaPixels, 0, 32, 0xFF, 0xFF00, 0xFF0000, 0xFF000000),
            TexelFormat.B8G8R8A8_UNORM => (Rgb | AlphaPixels, 0, 32, 0xFF0000, 0xFF00, 0xFF, 0xFF000000),
            TexelFormat.B8G8R8_UNORM => (Rgb, 0, 24, 0xFF0000, 0xFF00, 0xFF, 0),
            TexelFormat.R8G8B8_UNORM => (Rgb, 0, 24, 0xFF, 0xFF00, 0xFF0000, 0),
            TexelFormat.A2R10G10B10_UNORM_PACK32 => (Rgb | AlphaPixels, 0, 32, 0x3FF, 0xFFC00, 0x3FF00000, 0xC0000000),
            TexelFormat.R5G6B5_UNORM_PACK16 => (Rgb, 0, 16, 0xF800, 0x7E0, 0x1F, 0),
            TexelFormat.BC1_RGBA_UNORM_BLOCK or TexelFormat.BC1_RGB_UNORM_BLOCK => (FourCCFlag, Dxt1, 0, 0, 0, 0, 0),
            TexelFormat.BC2_UNORM_BLOCK => (FourCCFlag, Dxt3, 0, 0, 0, 0, 0),
            TexelFormat.BC3_UNORM_BLOCK => (FourCCFlag, Dxt5, 0, 0, 0, 0, 0),
            _ => null
        };

    /// <summary>Direct3D's most layers - a cube's faces counted - and depth slices of a texture.</summary>
    public const uint MostLayers = 2048;

    public const uint AlphaPixels = 0x1;
    public const uint AlphaOnly = 0x2;
    public const uint FourCCFlag = 0x4;
    public const uint PaletteIndexed8 = 0x20;
    public const uint Rgb = 0x40;
    public const uint Luminance = 0x20000;
    public const uint BumpDuDv = 0x80000;

    public static uint Code(string four) => four[0] | (uint)four[1] << 8 | (uint)four[2] << 16 | (uint)four[3] << 24;

    public static readonly uint Dx10 = Code("DX10");
    private const uint Dxt1 = 0x31545844;
    private const uint Dxt2 = 0x32545844;
    private const uint Dxt3 = 0x33545844;
    private const uint Dxt4 = 0x34545844;
    private const uint Dxt5 = 0x35545844;
    private const uint Ati1 = 0x31495441;
    private const uint Ati2 = 0x32495441;
    private const uint Bc4U = 0x55344342;
    private const uint Bc4S = 0x53344342;
    private const uint Bc5U = 0x55354342;
    private const uint Bc5S = 0x53354342;
    private const uint Rgbg = 0x47424752;
    private const uint Grgb = 0x42475247;
    private const uint Yuy2 = 0x32595559;
}
