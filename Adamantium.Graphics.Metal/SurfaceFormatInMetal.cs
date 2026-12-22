using System;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Metal;

/// <summary>What a <see cref="SurfaceFormat"/> is in Metal's terms: a format of the same bits in memory.</summary>
internal static class SurfaceFormatInMetal
{
    /// <summary>The Metal format of <paramref name="format"/>; throws where Metal has none.</summary>
    public static MetalPixelFormat MetalFormat(this SurfaceFormat format) => format.Value switch
    {
        PixelFormat.R8_UNORM => MetalPixelFormat.R8Unorm,
        PixelFormat.R8_SRGB => MetalPixelFormat.R8Unorm_sRGB,
        PixelFormat.R8_SNORM => MetalPixelFormat.R8Snorm,
        PixelFormat.R8_UINT => MetalPixelFormat.R8Uint,
        PixelFormat.R8_SINT => MetalPixelFormat.R8Sint,
        PixelFormat.R8G8_UNORM => MetalPixelFormat.RG8Unorm,
        PixelFormat.R8G8_SRGB => MetalPixelFormat.RG8Unorm_sRGB,
        PixelFormat.R8G8_SNORM => MetalPixelFormat.RG8Snorm,
        PixelFormat.R8G8_UINT => MetalPixelFormat.RG8Uint,
        PixelFormat.R8G8_SINT => MetalPixelFormat.RG8Sint,
        PixelFormat.R8G8B8A8_UNORM or PixelFormat.A8B8G8R8_UNORM_PACK32 => MetalPixelFormat.RGBA8Unorm,
        PixelFormat.R8G8B8A8_SRGB or PixelFormat.A8B8G8R8_SRGB_PACK32 => MetalPixelFormat.RGBA8Unorm_sRGB,
        PixelFormat.R8G8B8A8_SNORM or PixelFormat.A8B8G8R8_SNORM_PACK32 => MetalPixelFormat.RGBA8Snorm,
        PixelFormat.R8G8B8A8_UINT or PixelFormat.A8B8G8R8_UINT_PACK32 => MetalPixelFormat.RGBA8Uint,
        PixelFormat.R8G8B8A8_SINT or PixelFormat.A8B8G8R8_SINT_PACK32 => MetalPixelFormat.RGBA8Sint,
        PixelFormat.B8G8R8A8_UNORM => MetalPixelFormat.BGRA8Unorm,
        PixelFormat.B8G8R8A8_SRGB => MetalPixelFormat.BGRA8Unorm_sRGB,
        PixelFormat.A2B10G10R10_UNORM_PACK32 => MetalPixelFormat.RGB10A2Unorm,
        PixelFormat.A2B10G10R10_UINT_PACK32 => MetalPixelFormat.RGB10A2Uint,
        PixelFormat.A2R10G10B10_UNORM_PACK32 => MetalPixelFormat.BGR10A2Unorm,
        PixelFormat.B10G11R11_UFLOAT_PACK32 => MetalPixelFormat.RG11B10Float,
        PixelFormat.E5B9G9R9_UFLOAT_PACK32 => MetalPixelFormat.RGB9E5Float,
        PixelFormat.R16_UNORM => MetalPixelFormat.R16Unorm,
        PixelFormat.R16_SNORM => MetalPixelFormat.R16Snorm,
        PixelFormat.R16_UINT => MetalPixelFormat.R16Uint,
        PixelFormat.R16_SINT => MetalPixelFormat.R16Sint,
        PixelFormat.R16_SFLOAT => MetalPixelFormat.R16Float,
        PixelFormat.R16G16_UNORM => MetalPixelFormat.RG16Unorm,
        PixelFormat.R16G16_SNORM => MetalPixelFormat.RG16Snorm,
        PixelFormat.R16G16_UINT => MetalPixelFormat.RG16Uint,
        PixelFormat.R16G16_SINT => MetalPixelFormat.RG16Sint,
        PixelFormat.R16G16_SFLOAT => MetalPixelFormat.RG16Float,
        PixelFormat.R16G16B16A16_UNORM => MetalPixelFormat.RGBA16Unorm,
        PixelFormat.R16G16B16A16_SNORM => MetalPixelFormat.RGBA16Snorm,
        PixelFormat.R16G16B16A16_UINT => MetalPixelFormat.RGBA16Uint,
        PixelFormat.R16G16B16A16_SINT => MetalPixelFormat.RGBA16Sint,
        PixelFormat.R16G16B16A16_SFLOAT => MetalPixelFormat.RGBA16Float,
        PixelFormat.R32_UINT => MetalPixelFormat.R32Uint,
        PixelFormat.R32_SINT => MetalPixelFormat.R32Sint,
        PixelFormat.R32_SFLOAT => MetalPixelFormat.R32Float,
        PixelFormat.R32G32_UINT => MetalPixelFormat.RG32Uint,
        PixelFormat.R32G32_SINT => MetalPixelFormat.RG32Sint,
        PixelFormat.R32G32_SFLOAT => MetalPixelFormat.RG32Float,
        PixelFormat.R32G32B32A32_UINT => MetalPixelFormat.RGBA32Uint,
        PixelFormat.R32G32B32A32_SINT => MetalPixelFormat.RGBA32Sint,
        PixelFormat.R32G32B32A32_SFLOAT => MetalPixelFormat.RGBA32Float,
        PixelFormat.S8_UINT => MetalPixelFormat.Stencil8,
        PixelFormat.D16_UNORM => MetalPixelFormat.Depth16Unorm,

        // Apple's cards have no depth of 24 bits, and none of 16 with a stencil.
        PixelFormat.D32_SFLOAT or PixelFormat.X8_D24_UNORM_PACK32 => MetalPixelFormat.Depth32Float,
        PixelFormat.D32_SFLOAT_S8_UINT or PixelFormat.D24_UNORM_S8_UINT or PixelFormat.D16_UNORM_S8_UINT =>
            MetalPixelFormat.Depth32Float_Stencil8,
        _ => CompressedFormatOf(format)
    };

    /// <summary>Whether Metal makes the smaller levels of <paramref name="format"/>: it draws and filters it.</summary>
    public static bool IsDrawnAndFiltered(this SurfaceFormat format)
    {
        if (format.IsCompressed || format.HasDepthFormat() || format.HasStencilFormat() || format.PlaneCount > 1)
        {
            return false;
        }

        var name = format.Value.ToString();
        return !name.Contains("_UINT") && !name.Contains("_SINT") && format.Value is not PixelFormat.UNDEFINED;
    }

    private static MetalPixelFormat CompressedFormatOf(SurfaceFormat format) => format.Value switch
    {
        PixelFormat.BC1_RGB_UNORM_BLOCK or PixelFormat.BC1_RGBA_UNORM_BLOCK => MetalPixelFormat.BC1_RGBA,
        PixelFormat.BC1_RGB_SRGB_BLOCK or PixelFormat.BC1_RGBA_SRGB_BLOCK => MetalPixelFormat.BC1_RGBA_sRGB,
        PixelFormat.BC2_UNORM_BLOCK => MetalPixelFormat.BC2_RGBA,
        PixelFormat.BC2_SRGB_BLOCK => MetalPixelFormat.BC2_RGBA_sRGB,
        PixelFormat.BC3_UNORM_BLOCK => MetalPixelFormat.BC3_RGBA,
        PixelFormat.BC3_SRGB_BLOCK => MetalPixelFormat.BC3_RGBA_sRGB,
        PixelFormat.BC4_UNORM_BLOCK => MetalPixelFormat.BC4_RUnorm,
        PixelFormat.BC4_SNORM_BLOCK => MetalPixelFormat.BC4_RSnorm,
        PixelFormat.BC5_UNORM_BLOCK => MetalPixelFormat.BC5_RGUnorm,
        PixelFormat.BC5_SNORM_BLOCK => MetalPixelFormat.BC5_RGSnorm,
        PixelFormat.BC6H_UFLOAT_BLOCK => MetalPixelFormat.BC6H_RGBUfloat,
        PixelFormat.BC6H_SFLOAT_BLOCK => MetalPixelFormat.BC6H_RGBFloat,
        PixelFormat.BC7_UNORM_BLOCK => MetalPixelFormat.BC7_RGBAUnorm,
        PixelFormat.BC7_SRGB_BLOCK => MetalPixelFormat.BC7_RGBAUnorm_sRGB,
        PixelFormat.ETC2_R8G8B8_UNORM_BLOCK => MetalPixelFormat.ETC2_RGB8,
        PixelFormat.ETC2_R8G8B8_SRGB_BLOCK => MetalPixelFormat.ETC2_RGB8_sRGB,
        PixelFormat.ETC2_R8G8B8A1_UNORM_BLOCK => MetalPixelFormat.ETC2_RGB8A1,
        PixelFormat.ETC2_R8G8B8A1_SRGB_BLOCK => MetalPixelFormat.ETC2_RGB8A1_sRGB,
        PixelFormat.ETC2_R8G8B8A8_UNORM_BLOCK => MetalPixelFormat.EAC_RGBA8,
        PixelFormat.ETC2_R8G8B8A8_SRGB_BLOCK => MetalPixelFormat.EAC_RGBA8_sRGB,
        PixelFormat.EAC_R11_UNORM_BLOCK => MetalPixelFormat.EAC_R11Unorm,
        PixelFormat.EAC_R11_SNORM_BLOCK => MetalPixelFormat.EAC_R11Snorm,
        PixelFormat.EAC_R11G11_UNORM_BLOCK => MetalPixelFormat.EAC_RG11Unorm,
        PixelFormat.EAC_R11G11_SNORM_BLOCK => MetalPixelFormat.EAC_RG11Snorm,
        >= PixelFormat.ASTC_4x4_UNORM_BLOCK and <= PixelFormat.ASTC_12x12_SRGB_BLOCK => AstcFormatOf(format),
        _ => throw new NotSupportedException($"Metal has no textures of {format}.")
    };

    private static MetalPixelFormat AstcFormatOf(SurfaceFormat format)
    {
        // The names are alike: ASTC_8x6_UNORM_BLOCK is ASTC_8x6_LDR.
        var parts = format.Value.ToString().Split('_');
        return Enum.Parse<MetalPixelFormat>($"ASTC_{parts[1]}_{(parts[2] == "SRGB" ? "sRGB" : "LDR")}");
    }
}
