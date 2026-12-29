using System.Runtime.InteropServices;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Core;

/// <summary>
/// Decribes texture parameters which will be used to create or load texture
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TextureDescription
{
    /// <summary>
    /// The dimension of a texture.
    /// </summary>
    public TextureDimension Dimension;

    /// <summary>Width in texels, of every texture.</summary>
    public uint Width;

    /// <summary>Height in texels, of 2D, 3D and cube textures.</summary>
    public uint Height;

    /// <summary>Depth in texels, of 3D textures.</summary>
    public uint Depth;

    /// <summary>How many layers the texture has, for 1D, 2D and cube textures.</summary>
    public uint ArrayLayers;

    /// <summary>How many mip levels the texture has.</summary>
    public uint MipLevels;

    /// <summary>The texels' format.</summary>
    public SurfaceFormat Format;

    /// <summary>Samples a texel, for 2D textures.</summary>
    public MSAALevel Samples;

    /// <summary>What the texture is used for.</summary>
    public TextureUsage Usage;

    /// <summary>Whether queue families share the texture.</summary>
    public TextureSharing SharingMode;

    /// <summary>How the texels are laid out in memory.</summary>
    public TextureTiling ImageTiling;

    /// <summary>The layout the texture is made in.</summary>
    public TextureLayout InitialLayout;

    /// <summary>The layout the texture rests in between uses.</summary>
    public TextureLayout DesiredImageLayout;

    /// <summary>The parts of the texture its view reaches.</summary>
    public TextureAspects ImageAspect;

    /// <summary>Of a texture of Y'CbCr, how it is turned to RGB as it is sampled - through a texture-with-sampler
    /// parameter only; null for any other.</summary>
    public YCbCrConversion YCbCrConversion;

    /// <summary>
    /// Gets the staging description for this instance.
    /// </summary>
    /// <returns>A Staging description</returns>
    public TextureDescription ToStagingDescription()
    {
        var copy = this;
        copy.SharingMode = TextureSharing.Exclusive;
        copy.Samples = MSAALevel.None;
        copy.Usage = TextureUsage.Storage;
        return copy;
    }

    public bool Equals(TextureDescription other)
    {
        return Dimension == other.Dimension &&
               Width == other.Width &&
               Height == other.Height &&
               Depth == other.Depth &&
               ArrayLayers == other.ArrayLayers &&
               MipLevels == other.MipLevels &&
               Format == other.Format &&
               Samples == other.Samples &&
               Usage == other.Usage &&
               SharingMode == other.SharingMode &&
               ImageTiling == other.ImageTiling &&
               DesiredImageLayout == other.DesiredImageLayout &&
               Equals(YCbCrConversion, other.YCbCrConversion);
    }

    public override bool Equals(object obj)
    {
        return obj is TextureDescription other && Equals(other);
    }

    public override int GetHashCode()
    {
        unchecked
        {
            int hashCode = Dimension.GetHashCode();
            hashCode = (hashCode * 397) ^ (int)Width;
            hashCode = (hashCode * 397) ^ (int)Height;
            hashCode = (hashCode * 397) ^ (int)Depth;
            hashCode = (hashCode * 397) ^ (int)ArrayLayers;
            hashCode = (hashCode * 397) ^ (int)MipLevels;
            hashCode = (hashCode * 397) ^ Format.GetHashCode();
            hashCode = (hashCode * 397) ^ Samples.GetHashCode();
            hashCode = (hashCode * 397) ^ Usage.GetHashCode();
            hashCode = (hashCode * 397) ^ SharingMode.GetHashCode();
            hashCode = (hashCode * 397) ^ ImageTiling.GetHashCode();
            hashCode = (hashCode * 397) ^ DesiredImageLayout.GetHashCode();
            hashCode = (hashCode * 397) ^ (YCbCrConversion?.GetHashCode() ?? 0);

            return hashCode;
        }
    }

    public static bool operator ==(TextureDescription left, TextureDescription right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(TextureDescription left, TextureDescription right)
    {
        return !left.Equals(right);
    }

    /// <summary>
    /// Performs an explicit conversion from <see cref="ImageDescription"/> to <see cref="TextureDescription"/>.
    /// </summary>
    /// <param name="description">The image description.</param>
    /// <returns>The result of the conversion.</returns>
    public static implicit operator ImageDescription(TextureDescription description)
    {
        return new ImageDescription()
        {
            Dimension = description.Dimension,
            Width = description.Width,
            Height = description.Height,
            Depth = description.Depth,
            ArraySize = description.ArrayLayers,
            MipLevels = description.MipLevels,
            Format = description.Format,
        };
    }

    /// <summary>
    /// Performs an explicit conversion from <see cref="ImageDescription"/> to <see cref="TextureDescription"/>.
    /// </summary>
    /// <param name="description">The image description.</param>
    /// <returns>The result of the conversion.</returns>
    public static implicit operator TextureDescription(ImageDescription description)
    {
        return new TextureDescription()
        {
            Dimension = description.Dimension,
            Width = description.Width,
            Height = description.Height,
            Depth = description.Depth,
            ArrayLayers = description.ArraySize,
            MipLevels = description.MipLevels,
            Format = description.Format,
            Samples = MSAALevel.None,
            Usage = TextureUsage.Sampled,
            ImageTiling = TextureTiling.Optimal,
            SharingMode = TextureSharing.Exclusive,
            InitialLayout = TextureLayout.Undefined,
            ImageAspect = TextureAspects.Color,
        };
    }
}
