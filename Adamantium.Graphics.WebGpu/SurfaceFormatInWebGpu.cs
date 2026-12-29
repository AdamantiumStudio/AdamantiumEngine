using System;
using System.Runtime.Versioning;
using Adamantium.Imaging;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>What a <see cref="SurfaceFormat"/> is in WebGPU's terms: a format of the same bits in memory.</summary>
[SupportedOSPlatform("browser")]
internal static class SurfaceFormatInWebGpu
{
    /// <summary>The WebGPU format of <paramref name="format"/>; throws where WebGPU or the card has none.</summary>
    public static GpuTextureFormat WebGpuFormat(this SurfaceFormat format, WebGpuGraphicsAdapter adapter)
    {
        var found = FormatOf(format, adapter);
        if (found == null || FeatureOf(format) is { } feature && !adapter.Has(feature))
        {
            throw new NotSupportedException($"{adapter.Name} has no textures of {format} on WebGPU.");
        }

        return found.Value;
    }

    /// <summary>Whether a pass draws into <paramref name="format"/> and a shader samples it linearly.</summary>
    public static bool IsDrawnAndFiltered(this SurfaceFormat format, WebGpuGraphicsAdapter adapter) =>
        format.Value switch
        {
            PixelFormat.R8_UNORM or PixelFormat.R8G8_UNORM or PixelFormat.R8G8B8A8_UNORM or PixelFormat.R8G8B8A8_SRGB
                or PixelFormat.B8G8R8A8_UNORM or PixelFormat.B8G8R8A8_SRGB or PixelFormat.A8B8G8R8_UNORM_PACK32
                or PixelFormat.A8B8G8R8_SRGB_PACK32 or PixelFormat.A2B10G10R10_UNORM_PACK32 or PixelFormat.R16_SFLOAT
                or PixelFormat.R16G16_SFLOAT or PixelFormat.R16G16B16A16_SFLOAT => true,
            PixelFormat.B10G11R11_UFLOAT_PACK32 => adapter.Has(GpuFeatureName.Rg11B10UfloatRenderable),
            PixelFormat.R32_SFLOAT or PixelFormat.R32G32_SFLOAT or PixelFormat.R32G32B32A32_SFLOAT =>
                adapter.Has(GpuFeatureName.Float32Filterable),
            _ => false
        };

    /// <summary>Whether a shader reads <paramref name="format"/> as a color, blended between texels.</summary>
    public static bool IsFiltered(this SurfaceFormat format, WebGpuGraphicsAdapter adapter) => format.Value switch
    {
        PixelFormat.R16_UNORM or PixelFormat.R16_SNORM or PixelFormat.R16G16_UNORM or PixelFormat.R16G16_SNORM
            or PixelFormat.R16G16B16A16_UNORM or PixelFormat.R16G16B16A16_SNORM or PixelFormat.S8_UINT => false,
        PixelFormat.R32_SFLOAT or PixelFormat.R32G32_SFLOAT or PixelFormat.R32G32B32A32_SFLOAT =>
            adapter.Has(GpuFeatureName.Float32Filterable),
        _ => !format.HasDepthFormat() && !IsInteger(format)
    };

    private static bool IsInteger(SurfaceFormat format)
    {
        var name = format.Value.ToString();
        return name.Contains("_UINT") || name.Contains("_SINT");
    }

    private static GpuFeatureName? FeatureOf(SurfaceFormat format)
    {
        var name = format.Value.ToString();
        if (name.StartsWith("BC")) return GpuFeatureName.TextureCompressionBc;
        if (name.StartsWith("ETC2") || name.StartsWith("EAC")) return GpuFeatureName.TextureCompressionEtc2;
        if (name.StartsWith("ASTC")) return GpuFeatureName.TextureCompressionAstc;
        return format.Value switch
        {
            PixelFormat.R16_UNORM or PixelFormat.R16_SNORM or PixelFormat.R16G16_UNORM or PixelFormat.R16G16_SNORM
                or PixelFormat.R16G16B16A16_UNORM or PixelFormat.R16G16B16A16_SNORM =>
                GpuFeatureName.TextureFormatsTier1,
            _ => null
        };
    }

    private static GpuTextureFormat? FormatOf(SurfaceFormat format, WebGpuGraphicsAdapter adapter) =>
        format.Value switch
        {
            PixelFormat.R8_UNORM => GpuTextureFormat.R8Unorm,
            PixelFormat.R8_SNORM => GpuTextureFormat.R8Snorm,
            PixelFormat.R8_UINT => GpuTextureFormat.R8Uint,
            PixelFormat.R8_SINT => GpuTextureFormat.R8Sint,
            PixelFormat.R8G8_UNORM => GpuTextureFormat.Rg8Unorm,
            PixelFormat.R8G8_SNORM => GpuTextureFormat.Rg8Snorm,
            PixelFormat.R8G8_UINT => GpuTextureFormat.Rg8Uint,
            PixelFormat.R8G8_SINT => GpuTextureFormat.Rg8Sint,
            PixelFormat.R8G8B8A8_UNORM or PixelFormat.A8B8G8R8_UNORM_PACK32 => GpuTextureFormat.Rgba8Unorm,
            PixelFormat.R8G8B8A8_SRGB or PixelFormat.A8B8G8R8_SRGB_PACK32 => GpuTextureFormat.Rgba8UnormSrgb,
            PixelFormat.R8G8B8A8_SNORM or PixelFormat.A8B8G8R8_SNORM_PACK32 => GpuTextureFormat.Rgba8Snorm,
            PixelFormat.R8G8B8A8_UINT or PixelFormat.A8B8G8R8_UINT_PACK32 => GpuTextureFormat.Rgba8Uint,
            PixelFormat.R8G8B8A8_SINT or PixelFormat.A8B8G8R8_SINT_PACK32 => GpuTextureFormat.Rgba8Sint,
            PixelFormat.B8G8R8A8_UNORM => GpuTextureFormat.Bgra8Unorm,
            PixelFormat.B8G8R8A8_SRGB => GpuTextureFormat.Bgra8UnormSrgb,
            PixelFormat.A2B10G10R10_UNORM_PACK32 => GpuTextureFormat.Rgb10A2Unorm,
            PixelFormat.A2B10G10R10_UINT_PACK32 => GpuTextureFormat.Rgb10A2Uint,
            PixelFormat.B10G11R11_UFLOAT_PACK32 => GpuTextureFormat.Rg11B10Ufloat,
            PixelFormat.E5B9G9R9_UFLOAT_PACK32 => GpuTextureFormat.Rgb9E5Ufloat,
            PixelFormat.R16_UNORM => GpuTextureFormat.R16Unorm,
            PixelFormat.R16_SNORM => GpuTextureFormat.R16Snorm,
            PixelFormat.R16_UINT => GpuTextureFormat.R16Uint,
            PixelFormat.R16_SINT => GpuTextureFormat.R16Sint,
            PixelFormat.R16_SFLOAT => GpuTextureFormat.R16Float,
            PixelFormat.R16G16_UNORM => GpuTextureFormat.Rg16Unorm,
            PixelFormat.R16G16_SNORM => GpuTextureFormat.Rg16Snorm,
            PixelFormat.R16G16_UINT => GpuTextureFormat.Rg16Uint,
            PixelFormat.R16G16_SINT => GpuTextureFormat.Rg16Sint,
            PixelFormat.R16G16_SFLOAT => GpuTextureFormat.Rg16Float,
            PixelFormat.R16G16B16A16_UNORM => GpuTextureFormat.Rgba16Unorm,
            PixelFormat.R16G16B16A16_SNORM => GpuTextureFormat.Rgba16Snorm,
            PixelFormat.R16G16B16A16_UINT => GpuTextureFormat.Rgba16Uint,
            PixelFormat.R16G16B16A16_SINT => GpuTextureFormat.Rgba16Sint,
            PixelFormat.R16G16B16A16_SFLOAT => GpuTextureFormat.Rgba16Float,
            PixelFormat.R32_UINT => GpuTextureFormat.R32Uint,
            PixelFormat.R32_SINT => GpuTextureFormat.R32Sint,
            PixelFormat.R32_SFLOAT => GpuTextureFormat.R32Float,
            PixelFormat.R32G32_UINT => GpuTextureFormat.Rg32Uint,
            PixelFormat.R32G32_SINT => GpuTextureFormat.Rg32Sint,
            PixelFormat.R32G32_SFLOAT => GpuTextureFormat.Rg32Float,
            PixelFormat.R32G32B32A32_UINT => GpuTextureFormat.Rgba32Uint,
            PixelFormat.R32G32B32A32_SINT => GpuTextureFormat.Rgba32Sint,
            PixelFormat.R32G32B32A32_SFLOAT => GpuTextureFormat.Rgba32Float,
            PixelFormat.S8_UINT => GpuTextureFormat.Stencil8,
            PixelFormat.D16_UNORM => GpuTextureFormat.Depth16Unorm,
            PixelFormat.X8_D24_UNORM_PACK32 => GpuTextureFormat.Depth24Plus,
            PixelFormat.D32_SFLOAT => GpuTextureFormat.Depth32Float,
            PixelFormat.D16_UNORM_S8_UINT or PixelFormat.D24_UNORM_S8_UINT => GpuTextureFormat.Depth24PlusStencil8,
            PixelFormat.D32_SFLOAT_S8_UINT => adapter.Has(GpuFeatureName.Depth32FloatStencil8)
                ? GpuTextureFormat.Depth32FloatStencil8
                : GpuTextureFormat.Depth24PlusStencil8,
            _ => CompressedFormatOf(format)
        };

    private static GpuTextureFormat? CompressedFormatOf(SurfaceFormat format) => format.Value switch
    {
        PixelFormat.BC1_RGB_UNORM_BLOCK or PixelFormat.BC1_RGBA_UNORM_BLOCK => GpuTextureFormat.Bc1RgbaUnorm,
        PixelFormat.BC1_RGB_SRGB_BLOCK or PixelFormat.BC1_RGBA_SRGB_BLOCK => GpuTextureFormat.Bc1RgbaUnormSrgb,
        PixelFormat.BC2_UNORM_BLOCK => GpuTextureFormat.Bc2RgbaUnorm,
        PixelFormat.BC2_SRGB_BLOCK => GpuTextureFormat.Bc2RgbaUnormSrgb,
        PixelFormat.BC3_UNORM_BLOCK => GpuTextureFormat.Bc3RgbaUnorm,
        PixelFormat.BC3_SRGB_BLOCK => GpuTextureFormat.Bc3RgbaUnormSrgb,
        PixelFormat.BC4_UNORM_BLOCK => GpuTextureFormat.Bc4RUnorm,
        PixelFormat.BC4_SNORM_BLOCK => GpuTextureFormat.Bc4RSnorm,
        PixelFormat.BC5_UNORM_BLOCK => GpuTextureFormat.Bc5RgUnorm,
        PixelFormat.BC5_SNORM_BLOCK => GpuTextureFormat.Bc5RgSnorm,
        PixelFormat.BC6H_UFLOAT_BLOCK => GpuTextureFormat.Bc6HRgbUfloat,
        PixelFormat.BC6H_SFLOAT_BLOCK => GpuTextureFormat.Bc6HRgbFloat,
        PixelFormat.BC7_UNORM_BLOCK => GpuTextureFormat.Bc7RgbaUnorm,
        PixelFormat.BC7_SRGB_BLOCK => GpuTextureFormat.Bc7RgbaUnormSrgb,
        >= PixelFormat.ETC2_R8G8B8_UNORM_BLOCK and <= PixelFormat.EAC_R11G11_SNORM_BLOCK =>
            GpuTextureFormat.Etc2Rgb8Unorm + (format.Value - PixelFormat.ETC2_R8G8B8_UNORM_BLOCK),
        >= PixelFormat.ASTC_4x4_UNORM_BLOCK and <= PixelFormat.ASTC_12x12_SRGB_BLOCK =>
            GpuTextureFormat.Astc4x4Unorm + (format.Value - PixelFormat.ASTC_4x4_UNORM_BLOCK),
        _ => null
    };
}
