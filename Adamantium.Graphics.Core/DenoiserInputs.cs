namespace Adamantium.Graphics.Core;

/// <summary>A frame as its rays left it, for a <see cref="Denoiser"/>: the light they brought, with its noise, and what
/// they met first, without any. Reflections stay sharp where a mirror is told as what is seen in it.</summary>
public readonly record struct DenoiserInputs
{
    /// <summary>The light along each pixel's path, linear.</summary>
    public required ITexture Light { get; init; }

    /// <summary>One texel of <c>R16_SFLOAT</c>: how many times brighter the light is to be looked at, for noise to be
    /// told from shadows. The clean picture is as bright as the light.</summary>
    public required ITexture Exposure { get; init; }

    /// <summary>The depth of the surface met first, 1 the nearest and 0 the farthest.</summary>
    public required ITexture Depth { get; init; }

    /// <summary>From where that surface is to where it was in the frame before, in pixels of these textures; in a
    /// mirror, of the image it shows.</summary>
    public required ITexture Motion { get; init; }

    /// <summary>The color it scatters light in, linear; with the color of what it mirrors added, if it is smooth.
    /// </summary>
    public required ITexture DiffuseAlbedo { get; init; }

    /// <summary>The color it mirrors light in, linear; times the color of what it mirrors, if it is smooth.</summary>
    public required ITexture SpecularAlbedo { get; init; }

    /// <summary>Its normal in the world, of unit length; in a mirror, that of what is seen, as the mirror shows it.
    /// </summary>
    public required ITexture Normal { get; init; }

    /// <summary>How rough it is, 0 a mirror.</summary>
    public required ITexture Roughness { get; init; }

    /// <summary>How far from the middle of each pixel its ray went, in pixels, alike for all of them.</summary>
    public required Vector2F Jitter { get; init; }

    /// <summary>Whether the frame has nothing to do with the one before it.</summary>
    public bool StartsAnew { get; init; }
}
