using System;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Core;

/// <summary>How a texture of Y'CbCr - a video frame - is turned to RGB as a shader samples it: its format, the matrix
/// its values were made by and their range. A texture made with one (<see cref="TextureDescription.YCbCrConversion"/>)
/// is read through a texture-with-sampler parameter (Slang <c>Sampler2D</c>), whose sampler the GPU turns its texels to
/// RGB with. Equal conversions are one: textures of equal ones share the shaders that read them.</summary>
public sealed class YCbCrConversion : IEquatable<YCbCrConversion>
{
    /// <summary>A conversion of textures of <paramref name="format"/>, whose values were made by
    /// <paramref name="matrix"/> and are in <paramref name="range"/>.</summary>
    public YCbCrConversion(SurfaceFormat format, YCbCrMatrix matrix, YCbCrRange range)
    {
        Format = format;
        Matrix = matrix;
        Range = range;
    }

    /// <summary>The format of the textures: Y'CbCr in planes, <see cref="SurfaceFormat.G8B8R8TwoPlane420"/> and the
    /// like.</summary>
    public SurfaceFormat Format { get; }

    /// <summary>The matrix the values were made from R'G'B' by.</summary>
    public YCbCrMatrix Matrix { get; }

    /// <summary>The values the channels take.</summary>
    public YCbCrRange Range { get; }

    public bool Equals(YCbCrConversion other) =>
        other is not null && Format == other.Format && Matrix == other.Matrix && Range == other.Range;

    public override bool Equals(object obj) => obj is YCbCrConversion other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Format, Matrix, Range);

    public override string ToString() => $"{Format.Value} {Matrix} {Range}";
}
