using Adamantium.Imaging;

namespace Adamantium.Graphics.Core;

/// <summary>What a <see cref="Denoiser"/> is made for: the sizes of what it takes and gives, and the formats of the
/// textures.</summary>
public readonly record struct DenoiserDescription
{
    public DenoiserDescription()
    {
    }

    /// <summary>The size the rays are traced in.</summary>
    public required uint InputWidth { get; init; }

    /// <inheritdoc cref="InputWidth"/>
    public required uint InputHeight { get; init; }

    /// <summary>The size of the clean picture, that of the rays or up to three times as large.</summary>
    public required uint OutputWidth { get; init; }

    /// <inheritdoc cref="OutputWidth"/>
    public required uint OutputHeight { get; init; }

    public SurfaceFormat LightFormat { get; init; } = PixelFormat.R16G16B16A16_SFLOAT;

    public SurfaceFormat DepthFormat { get; init; } = PixelFormat.R32_SFLOAT;

    public SurfaceFormat MotionFormat { get; init; } = PixelFormat.R16G16_SFLOAT;

    public SurfaceFormat DiffuseAlbedoFormat { get; init; } = PixelFormat.R8G8B8A8_UNORM;

    public SurfaceFormat SpecularAlbedoFormat { get; init; } = PixelFormat.R8G8B8A8_UNORM;

    public SurfaceFormat NormalFormat { get; init; } = PixelFormat.R16G16B16A16_SFLOAT;

    public SurfaceFormat RoughnessFormat { get; init; } = PixelFormat.R8_UNORM;

    public SurfaceFormat OutputFormat { get; init; } = PixelFormat.R16G16B16A16_SFLOAT;
}
