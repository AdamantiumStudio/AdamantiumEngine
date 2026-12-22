using Adamantium.Graphics.Core.Models;

namespace Adamantium.Graphics.Core;

/// <summary>
/// The standard samplers. A sampler is only a description, so one set serves every device.
/// </summary>
public static class SamplerStates
{
    /// <summary>
    /// Linear filtering with texture coordinate wrapping.
    /// </summary>
    public static readonly SamplerState LinearRepeat =
        GetSamplerSate(nameof(LinearRepeat), TextureFilter.Linear, TextureAddressMode.Repeat, false);

    /// <summary>
    /// Linear filtering with texture coordinate clamping to border.
    /// </summary>
    public static readonly SamplerState LinearClampToBorder =
        GetSamplerSate(nameof(LinearClampToBorder), TextureFilter.Linear, TextureAddressMode.ClampToBorder, false);

    /// <summary>
    /// Linear filtering with texture coordinate clamping to edge.
    /// </summary>
    public static readonly SamplerState LinearClampToEdge =
        GetSamplerSate(nameof(LinearClampToEdge), TextureFilter.Linear, TextureAddressMode.ClampToEdge, false);

    /// <summary>
    /// A picture enlarged in hard squares - the nearest texel, no blend between them - and reduced smoothly, so it does
    /// not shimmer; texture coordinates clamped to the edge. CSS's <c>image-rendering: pixelated</c>.
    /// </summary>
    public static readonly SamplerState PixelatedClampToEdge =
        GetSamplerSate(nameof(PixelatedClampToEdge), TextureFilter.Linear, TextureAddressMode.ClampToEdge, false,
            magFilter: TextureFilter.Nearest);

    /// <summary>
    /// Linear filtering with texture coordinate mirroring.
    /// </summary>
    public static readonly SamplerState LinearMirror =
        GetSamplerSate(nameof(LinearMirror), TextureFilter.Linear, TextureAddressMode.MirrorClampToEdge, false);

    /// <summary>
    /// Anisotropic filtering with texture coordinate wrapping.
    /// </summary>
    public static readonly SamplerState AnisotropicRepeat =
        GetSamplerSate(nameof(AnisotropicRepeat), TextureFilter.Linear, TextureAddressMode.Repeat);

    /// <summary>
    /// Anisotropic filtering with texture coordinate clamping.
    /// </summary>
    public static readonly SamplerState AnisotropicClampToBorder =
        GetSamplerSate(nameof(AnisotropicClampToBorder), TextureFilter.Linear, TextureAddressMode.ClampToBorder);

    /// <summary>
    /// Anisotropic filtering with texture coordinate clamping.
    /// </summary>
    public static readonly SamplerState AnisotropicClampToEdge =
        GetSamplerSate(nameof(AnisotropicClampToEdge), TextureFilter.Linear, TextureAddressMode.ClampToEdge);

    /// <summary>
    /// Anisotropic filtering with texture coordinate mirroring.
    /// </summary>
    public static readonly SamplerState AnisotropicMirror =
        GetSamplerSate(nameof(AnisotropicMirror), TextureFilter.Linear, TextureAddressMode.MirrorClampToEdge);

    /// <summary>
    /// Plain bilinear with anisotropy off: an MSDF atlas has no mips, and anisotropic taps average the distance field
    /// into soft glyph edges.
    /// </summary>
    public static readonly SamplerState LinearFont =
        GetSamplerSate(nameof(LinearFont), TextureFilter.Linear, TextureAddressMode.Repeat, false);

    public static readonly SamplerState NearestFont =
        GetSamplerSate(nameof(NearestFont), TextureFilter.Nearest, TextureAddressMode.Repeat);

    /// <summary>
    /// Default state is using linear filtering with texture coordinate clamping.
    /// </summary>
    public static readonly SamplerState Default = AnisotropicClampToBorder;

    private static SamplerState GetSamplerSate(
        string name,
        TextureFilter filter,
        TextureAddressMode addressMode,
        bool anisotropyEnabled = true,
        float maxAnisotropy = 16,
        bool unnormalizedCoordinates = false,
        bool compareEnabled = false,
        CompareFunction compareFunction = CompareFunction.Always,
        TextureFilter? magFilter = null)
    {
        return SamplerState.New(name, new SamplerDescription
        {
            MagFilter = magFilter ?? filter,
            MinFilter = filter,
            MipmapFilter = TextureFilter.Linear,
            AddressModeU = addressMode,
            AddressModeV = addressMode,
            AddressModeW = addressMode,
            AnisotropyEnabled = anisotropyEnabled,
            MaxAnisotropy = maxAnisotropy,
            BorderColor = SamplerBorderColor.IntOpaqueWhite,
            UnnormalizedCoordinates = unnormalizedCoordinates,
            CompareEnabled = compareEnabled,
            CompareFunction = compareFunction
        });
    }
}