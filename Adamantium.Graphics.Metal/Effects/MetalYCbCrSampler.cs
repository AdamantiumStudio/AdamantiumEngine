using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Vulkan.Spirv;
using Adamantium.Vulkan.Spirv.Cross;
using Adamantium.Vulkan.Spirv.Reflection;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>How a shader on Metal samples a picture of Y'CbCr as RGB: SPIRV-Cross writes the sampler and the matrix into
/// the shader itself, as Metal has no sampler that converts.</summary>
internal static class MetalYCbCrSampler
{
    private const uint BitsOfChannel = 8;

    /// <summary>Has the texture with a sampler at this set and binding read through <paramref name="conversion"/>.</summary>
    public static void Describe(SpirvCompiler compiler, uint set, uint binding, YCbCrConversion conversion) =>
        SpirvResultHelper.CheckResult(
            compiler.MslRemapConstexprSamplerByBindingYcbcr(set, binding, CreateSampler(), Create(conversion)),
            nameof(compiler.MslRemapConstexprSamplerByBindingYcbcr));

    private static SpvcMslConstexprSampler CreateSampler() => new()
    {
        Coord = MslSamplerCoord.CoordNormalized,
        Min_filter = MslSamplerFilter.Linear,
        Mag_filter = MslSamplerFilter.Linear,
        Mip_filter = MslSamplerMipFilter.None,
        S_address = MslSamplerAddress.ClampToEdge,
        T_address = MslSamplerAddress.ClampToEdge,
        R_address = MslSamplerAddress.ClampToEdge,
        Max_anisotropy = 1
    };

    // Nearest is one sample of the color by the linear sampler above; Linear would mix four, interpolated already. So the
    // color is midway between two pixels, half a pixel from where decoders put it: the shader can not move it.
    private static SpvcMslSamplerYcbcrConversion Create(YCbCrConversion conversion) => new()
    {
        Planes = (uint)conversion.Format.PlaneCount,
        Resolution = MslFormatResolution._420,
        Chroma_filter = MslSamplerFilter.Nearest,
        X_chroma_offset = MslChromaLocation.Midpoint,
        Y_chroma_offset = MslChromaLocation.Midpoint,
        Swizzle =
        [
            MslComponentSwizzle.Identity, MslComponentSwizzle.Identity, MslComponentSwizzle.Identity,
            MslComponentSwizzle.Identity
        ],
        Ycbcr_model = conversion.Matrix switch
        {
            YCbCrMatrix.Bt601 => MslSamplerYcbcrModelConversion.YcbcrBt601,
            YCbCrMatrix.Bt2020 => MslSamplerYcbcrModelConversion.YcbcrBt2020,
            _ => MslSamplerYcbcrModelConversion.YcbcrBt709
        },
        Ycbcr_range = conversion.Range == YCbCrRange.Full ? MslSamplerYcbcrRange.ItuFull : MslSamplerYcbcrRange.ItuNarrow,
        Bpc = BitsOfChannel
    };
}
