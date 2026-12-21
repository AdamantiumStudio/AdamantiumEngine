using System;
using System.Runtime.InteropServices;

namespace Adamantium.Imaging;

/// <summary>A pixel format: a <see cref="TexelFormat"/>, to and from which it converts, with its size. The formats
/// pictures are most often in have names of their own here, <c>SurfaceFormat.R8G8B8A8.UNorm</c> and the like; any
/// other is its <see cref="TexelFormat"/>.</summary>
[StructLayout(LayoutKind.Sequential, Size = 4)]
public readonly struct SurfaceFormat : IEquatable<SurfaceFormat>
{
    /// <summary>The format.</summary>
    public readonly TexelFormat Value;

    private SurfaceFormat(TexelFormat format)
    {
        Value = format;
    }

    /// <summary>No format.</summary>
    public static readonly SurfaceFormat Undefined = new(TexelFormat.UNDEFINED);

    public int SizeInBits => TexelBlocks.SizeInBits(Value);

    public int SizeInBytes => SizeInBits >> 3;

    /// <summary>The bytes <paramref name="width"/> by <paramref name="height"/> texels take, in whole blocks.</summary>
    public long SizeInBytesOf(uint width, uint height)
    {
        if (SizeInBits == 0)
        {
            return 0;
        }

        var (rowBytes, rows) = TexelBlocks.Rows(Value, width, height);
        return rowBytes * rows;
    }

    /// <summary>The planes the format keeps its channels in: 2 for Y' in one and CbCr in the other (NV12), else 1.
    /// </summary>
    public int PlaneCount => Value switch
    {
        TexelFormat.G8_B8R8_2PLANE_420_UNORM or TexelFormat.G8_B8R8_2PLANE_422_UNORM
            or TexelFormat.G8_B8R8_2PLANE_444_UNORM or TexelFormat.G10X6_B10X6R10X6_2PLANE_420_UNORM_3PACK16
            or TexelFormat.G16_B16R16_2PLANE_420_UNORM => 2,
        TexelFormat.G8_B8_R8_3PLANE_420_UNORM or TexelFormat.G8_B8_R8_3PLANE_422_UNORM
            or TexelFormat.G8_B8_R8_3PLANE_444_UNORM => 3,
        _ => 1
    };

    /// <summary>Whether the format is compressed: its texels kept in blocks of several, not each alone.</summary>
    public bool IsCompressed => TexelBlocks.Of(Value).Width > 1;

    /// <summary>Whether the format has a depth part.</summary>
    public bool HasDepthFormat() =>
        Value is TexelFormat.D16_UNORM or TexelFormat.D32_SFLOAT or TexelFormat.X8_D24_UNORM_PACK32
            or TexelFormat.D16_UNORM_S8_UINT or TexelFormat.D24_UNORM_S8_UINT or TexelFormat.D32_SFLOAT_S8_UINT;

    /// <summary>Whether the format has a stencil part.</summary>
    public bool HasStencilFormat() =>
        Value is TexelFormat.D16_UNORM_S8_UINT or TexelFormat.D24_UNORM_S8_UINT or TexelFormat.D32_SFLOAT_S8_UINT
            or TexelFormat.S8_UINT;

    /// <summary>Whether this format is written in the linear color space: a float format holds linear values as they
    /// are, an sRGB format encodes them as they are written. Any other is written in sRGB.</summary>
    public bool SupportsLinearColorSpace =>
        Value is TexelFormat.R16G16B16A16_SFLOAT or TexelFormat.R32G32B32A32_SFLOAT
            or TexelFormat.B10G11R11_UFLOAT_PACK32 or TexelFormat.R8G8B8A8_SRGB or TexelFormat.B8G8R8A8_SRGB
            or TexelFormat.A8B8G8R8_SRGB_PACK32;

    /// <summary>Gray of 8 bits.</summary>
    public static class R8
    {
        /// <summary><see cref="TexelFormat.R8_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(TexelFormat.R8_UNORM);
    }

    /// <summary>RGB of 8 bits a channel.</summary>
    public static class R8G8B8
    {
        /// <summary><see cref="TexelFormat.R8G8B8_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(TexelFormat.R8G8B8_UNORM);
    }

    /// <summary>RGBA of 8 bits a channel.</summary>
    public static class R8G8B8A8
    {
        /// <summary><see cref="TexelFormat.R8G8B8A8_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(TexelFormat.R8G8B8A8_UNORM);
    }

    /// <summary>BGRA of 8 bits a channel.</summary>
    public static class B8G8R8A8
    {
        /// <summary><see cref="TexelFormat.B8G8R8A8_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(TexelFormat.B8G8R8A8_UNORM);
    }

    /// <summary>RGBA of 16 bits a channel.</summary>
    public static class R16G16B16A16
    {
        /// <summary><see cref="TexelFormat.R16G16B16A16_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(TexelFormat.R16G16B16A16_UNORM);
    }

    public static implicit operator TexelFormat(SurfaceFormat format) => format.Value;

    public static implicit operator SurfaceFormat(TexelFormat format) => new(format);

    public bool Equals(SurfaceFormat other) => Value == other.Value;

    public override bool Equals(object obj) => obj is SurfaceFormat other && Equals(other);

    public override int GetHashCode() => (int)Value;

    public static bool operator ==(SurfaceFormat left, SurfaceFormat right) => left.Value == right.Value;

    public static bool operator !=(SurfaceFormat left, SurfaceFormat right) => left.Value != right.Value;

    public override string ToString() => Value.ToString();
}
