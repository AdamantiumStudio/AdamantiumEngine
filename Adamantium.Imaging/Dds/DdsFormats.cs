using System;
using System.Collections.Generic;
using System.Linq;

namespace Adamantium.Imaging.Dds;

/// <summary>The formats of DDS files as Vulkan formats: those of the DX10 header by their DXGI_FORMAT number, and the
/// older ones by four-character code or by their channels' bit masks (Microsoft, "DDS" and "DXGI_FORMAT").</summary>
internal static class DdsFormats
{
    private static readonly (uint Dxgi, PixelFormat Format)[] Table =
    [
        (1, PixelFormat.R32G32B32A32_SFLOAT), (2, PixelFormat.R32G32B32A32_SFLOAT), (3, PixelFormat.R32G32B32A32_UINT),
        (4, PixelFormat.R32G32B32A32_SINT), (5, PixelFormat.R32G32B32_SFLOAT), (6, PixelFormat.R32G32B32_SFLOAT),
        (7, PixelFormat.R32G32B32_UINT), (8, PixelFormat.R32G32B32_SINT), (9, PixelFormat.R16G16B16A16_UNORM),
        (10, PixelFormat.R16G16B16A16_SFLOAT), (11, PixelFormat.R16G16B16A16_UNORM), (12, PixelFormat.R16G16B16A16_UINT),
        (13, PixelFormat.R16G16B16A16_SNORM), (14, PixelFormat.R16G16B16A16_SINT), (15, PixelFormat.R32G32_SFLOAT),
        (16, PixelFormat.R32G32_SFLOAT), (17, PixelFormat.R32G32_UINT), (18, PixelFormat.R32G32_SINT),
        (23, PixelFormat.A2B10G10R10_UNORM_PACK32), (24, PixelFormat.A2B10G10R10_UNORM_PACK32),
        (25, PixelFormat.A2B10G10R10_UINT_PACK32), (26, PixelFormat.B10G11R11_UFLOAT_PACK32), (27, PixelFormat.R8G8B8A8_UNORM),
        (28, PixelFormat.R8G8B8A8_UNORM), (29, PixelFormat.R8G8B8A8_SRGB), (30, PixelFormat.R8G8B8A8_UINT),
        (31, PixelFormat.R8G8B8A8_SNORM), (32, PixelFormat.R8G8B8A8_SINT), (33, PixelFormat.R16G16_UNORM), (34, PixelFormat.R16G16_SFLOAT),
        (35, PixelFormat.R16G16_UNORM), (36, PixelFormat.R16G16_UINT), (37, PixelFormat.R16G16_SNORM), (38, PixelFormat.R16G16_SINT),
        (39, PixelFormat.R32_SFLOAT), (40, PixelFormat.R32_SFLOAT), (41, PixelFormat.R32_SFLOAT), (42, PixelFormat.R32_UINT),
        (43, PixelFormat.R32_SINT), (48, PixelFormat.R8G8_UNORM), (49, PixelFormat.R8G8_UNORM),
        (50, PixelFormat.R8G8_UINT), (51, PixelFormat.R8G8_SNORM), (52, PixelFormat.R8G8_SINT), (53, PixelFormat.R16_UNORM),
        (54, PixelFormat.R16_SFLOAT), (55, PixelFormat.R16_UNORM), (56, PixelFormat.R16_UNORM), (57, PixelFormat.R16_UINT),
        (58, PixelFormat.R16_SNORM), (59, PixelFormat.R16_SINT), (60, PixelFormat.R8_UNORM), (61, PixelFormat.R8_UNORM),
        (62, PixelFormat.R8_UINT), (63, PixelFormat.R8_SNORM), (64, PixelFormat.R8_SINT), (65, PixelFormat.A8_UNORM),
        (67, PixelFormat.E5B9G9R9_UFLOAT_PACK32), (68, PixelFormat.B8G8R8G8_422_UNORM), (69, PixelFormat.G8B8G8R8_422_UNORM), (70, PixelFormat.BC1_RGBA_UNORM_BLOCK), (71, PixelFormat.BC1_RGBA_UNORM_BLOCK),
        (72, PixelFormat.BC1_RGBA_SRGB_BLOCK), (73, PixelFormat.BC2_UNORM_BLOCK), (74, PixelFormat.BC2_UNORM_BLOCK),
        (75, PixelFormat.BC2_SRGB_BLOCK), (76, PixelFormat.BC3_UNORM_BLOCK), (77, PixelFormat.BC3_UNORM_BLOCK),
        (78, PixelFormat.BC3_SRGB_BLOCK), (79, PixelFormat.BC4_UNORM_BLOCK), (80, PixelFormat.BC4_UNORM_BLOCK),
        (81, PixelFormat.BC4_SNORM_BLOCK), (82, PixelFormat.BC5_UNORM_BLOCK), (83, PixelFormat.BC5_UNORM_BLOCK),
        (84, PixelFormat.BC5_SNORM_BLOCK), (85, PixelFormat.R5G6B5_UNORM_PACK16), (86, PixelFormat.A1R5G5B5_UNORM_PACK16),
        (87, PixelFormat.B8G8R8A8_UNORM), (88, PixelFormat.B8G8R8A8_UNORM), (90, PixelFormat.B8G8R8A8_UNORM),
        (91, PixelFormat.B8G8R8A8_SRGB), (92, PixelFormat.B8G8R8A8_UNORM), (93, PixelFormat.B8G8R8A8_SRGB),
        (94, PixelFormat.BC6H_UFLOAT_BLOCK), (95, PixelFormat.BC6H_UFLOAT_BLOCK), (96, PixelFormat.BC6H_SFLOAT_BLOCK),
        (97, PixelFormat.BC7_UNORM_BLOCK), (98, PixelFormat.BC7_UNORM_BLOCK), (99, PixelFormat.BC7_SRGB_BLOCK),
        (107, PixelFormat.G8B8G8R8_422_UNORM), (115, PixelFormat.A4R4G4B4_UNORM_PACK16), (191, PixelFormat.R4G4B4A4_UNORM_PACK16)
    ];

    private static readonly (uint Dxgi, PixelFormat Format)[] Astc = new (int Width, int Height)[]
        {
            (4, 4), (5, 4), (5, 5), (6, 5), (6, 6), (8, 5), (8, 6), (8, 8), (10, 5), (10, 6), (10, 8), (10, 10),
            (12, 10), (12, 12)
        }
        .SelectMany((block, i) => new[]
        {
            ((uint)(133 + i * 4), Enum.Parse<PixelFormat>($"ASTC_{block.Width}x{block.Height}_UNORM_BLOCK")),
            ((uint)(134 + i * 4), Enum.Parse<PixelFormat>($"ASTC_{block.Width}x{block.Height}_UNORM_BLOCK")),
            ((uint)(135 + i * 4), Enum.Parse<PixelFormat>($"ASTC_{block.Width}x{block.Height}_SRGB_BLOCK"))
        })
        .ToArray();

    private static readonly Dictionary<uint, PixelFormat> FromDxgi =
        Table.Concat(Astc).ToDictionary(entry => entry.Dxgi, entry => entry.Format);

    private static readonly Dictionary<PixelFormat, uint> ToDxgi = Written();

    private static Dictionary<PixelFormat, uint> Written()
    {
        var written = new Dictionary<PixelFormat, uint>
        {
            [PixelFormat.BC1_RGB_UNORM_BLOCK] = 71, [PixelFormat.BC1_RGB_SRGB_BLOCK] = 72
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
    public static PixelFormat OfDxgi(uint dxgi) => FromDxgi.GetValueOrDefault(dxgi, PixelFormat.UNDEFINED);

    /// <summary>The DXGI_FORMAT of <paramref name="format"/>, or 0.</summary>
    public static uint Dxgi(PixelFormat format) => ToDxgi.GetValueOrDefault(format);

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
    public static PixelFormat OfFourCC(uint fourCC) => fourCC switch
    {
        Rgbg or Grgb or Yuy2 => OfDxgi(DxgiOfFourCC(fourCC)),
        Dxt1 => PixelFormat.BC1_RGBA_UNORM_BLOCK,
        Dxt2 or Dxt3 => PixelFormat.BC2_UNORM_BLOCK,
        Dxt4 or Dxt5 => PixelFormat.BC3_UNORM_BLOCK,
        Ati1 or Bc4U => PixelFormat.BC4_UNORM_BLOCK,
        Bc4S => PixelFormat.BC4_SNORM_BLOCK,
        Ati2 or Bc5U => PixelFormat.BC5_UNORM_BLOCK,
        Bc5S => PixelFormat.BC5_SNORM_BLOCK,
        36 => PixelFormat.R16G16B16A16_UNORM,
        110 => PixelFormat.R16G16B16A16_SNORM,
        111 => PixelFormat.R16_SFLOAT,
        112 => PixelFormat.R16G16_SFLOAT,
        113 => PixelFormat.R16G16B16A16_SFLOAT,
        114 => PixelFormat.R32_SFLOAT,
        115 => PixelFormat.R32G32_SFLOAT,
        116 => PixelFormat.R32G32B32A32_SFLOAT,
        _ => PixelFormat.UNDEFINED
    };

    /// <summary>The Vulkan format of an older header's channels by their bit masks - RGB(A), luminance(-alpha),
    /// alpha alone, signed bump maps - and whether alpha it does not have is to be read as opaque; undefined for one not
    /// known. 10-10-10-2's masks are taken the other way round from what they say, as D3DX wrote them and Direct3D's
    /// loaders read them.</summary>
    public static (PixelFormat Format, bool Opaque) OfMasks(uint flags, uint bits, uint red, uint green, uint blue,
        uint alpha)
    {
        var hasAlpha = (flags & AlphaPixels) != 0;
        alpha = hasAlpha ? alpha : 0;
        if ((flags & Rgb) != 0)
        {
            return (bits, red, green, blue, alpha) switch
            {
                (32, 0xFF, 0xFF00, 0xFF0000, _) => (PixelFormat.R8G8B8A8_UNORM, alpha == 0),
                (32, 0xFF0000, 0xFF00, 0xFF, _) => (PixelFormat.B8G8R8A8_UNORM, alpha == 0),
                (32, 0x3FF, 0xFFC00, 0x3FF00000, _) => (PixelFormat.A2R10G10B10_UNORM_PACK32, alpha == 0),
                (32, 0x3FF00000, 0xFFC00, 0x3FF, _) => (PixelFormat.A2B10G10R10_UNORM_PACK32, alpha == 0),
                (32, 0xFFFF, 0xFFFF0000, 0, 0) => (PixelFormat.R16G16_UNORM, false),
                (32, 0xFFFFFFFF, 0, 0, 0) => (PixelFormat.R32_SFLOAT, false),
                (24, 0xFF0000, 0xFF00, 0xFF, 0) => (PixelFormat.B8G8R8_UNORM, false),
                (24, 0xFF, 0xFF00, 0xFF0000, 0) => (PixelFormat.R8G8B8_UNORM, false),
                (16, 0xF800, 0x7E0, 0x1F, 0) => (PixelFormat.R5G6B5_UNORM_PACK16, false),
                (16, 0x7C00, 0x3E0, 0x1F, _) => (PixelFormat.A1R5G5B5_UNORM_PACK16, alpha == 0),
                (16, 0xF00, 0xF0, 0xF, _) => (PixelFormat.A4R4G4B4_UNORM_PACK16, alpha == 0),
                _ => (PixelFormat.UNDEFINED, false)
            };
        }

        if ((flags & Luminance) != 0)
        {
            return (bits, hasAlpha) switch
            {
                (8, false) => (PixelFormat.R8_UNORM, false),
                (16, false) => (PixelFormat.R16_UNORM, false),
                (16, true) => (PixelFormat.R8G8_UNORM, false),
                _ => (PixelFormat.UNDEFINED, false)
            };
        }

        if ((flags & AlphaOnly) != 0 && bits == 8)
        {
            return (PixelFormat.R8_UNORM, false);
        }

        if ((flags & BumpDuDv) != 0)
        {
            return (bits, red, green) switch
            {
                (16, 0xFF, 0xFF00) => (PixelFormat.R8G8_SNORM, false),
                (32, 0xFF, 0xFF00) when blue == 0xFF0000 => (PixelFormat.R8G8B8A8_SNORM, false),
                (32, 0xFFFF, 0xFFFF0000) => (PixelFormat.R16G16_SNORM, false),
                _ => (PixelFormat.UNDEFINED, false)
            };
        }

        return (PixelFormat.UNDEFINED, false);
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
    public static (uint Flags, uint FourCC, uint Bits, uint Red, uint Green, uint Blue, uint Alpha)? Legacy(PixelFormat format)
        => format switch
        {
            PixelFormat.R8G8B8A8_UNORM => (Rgb | AlphaPixels, 0, 32, 0xFF, 0xFF00, 0xFF0000, 0xFF000000),
            PixelFormat.B8G8R8A8_UNORM => (Rgb | AlphaPixels, 0, 32, 0xFF0000, 0xFF00, 0xFF, 0xFF000000),
            PixelFormat.B8G8R8_UNORM => (Rgb, 0, 24, 0xFF0000, 0xFF00, 0xFF, 0),
            PixelFormat.R8G8B8_UNORM => (Rgb, 0, 24, 0xFF, 0xFF00, 0xFF0000, 0),
            PixelFormat.A2R10G10B10_UNORM_PACK32 => (Rgb | AlphaPixels, 0, 32, 0x3FF, 0xFFC00, 0x3FF00000, 0xC0000000),
            PixelFormat.R5G6B5_UNORM_PACK16 => (Rgb, 0, 16, 0xF800, 0x7E0, 0x1F, 0),
            PixelFormat.BC1_RGBA_UNORM_BLOCK or PixelFormat.BC1_RGB_UNORM_BLOCK => (FourCCFlag, Dxt1, 0, 0, 0, 0, 0),
            PixelFormat.BC2_UNORM_BLOCK => (FourCCFlag, Dxt3, 0, 0, 0, 0, 0),
            PixelFormat.BC3_UNORM_BLOCK => (FourCCFlag, Dxt5, 0, 0, 0, 0, 0),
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
