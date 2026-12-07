using System;
using System.Runtime.InteropServices;
using Adamantium.Vulkan.Core;

namespace Adamantium.Imaging;

/// <summary>A pixel format: a Vulkan <see cref="Format"/>, to and from which it converts, with its size. The formats
/// pictures are most often in have names of their own here, <c>SurfaceFormat.R8G8B8A8.UNorm</c> and the like; any
/// other is its <see cref="Format"/>.</summary>
[StructLayout(LayoutKind.Sequential, Size = 4)]
public readonly struct SurfaceFormat : IEquatable<SurfaceFormat>
{
    /// <summary>The Vulkan format.</summary>
    public readonly Format Value;

    private SurfaceFormat(Format format)
    {
        Value = format;
    }

    /// <summary>No format.</summary>
    public static readonly SurfaceFormat Undefined = new(Format.UNDEFINED);

    /// <summary>Bits a pixel takes - a block's for a compressed format.</summary>
    public int SizeInBits => FormatHelper.SizeOfInBits(Value);

    /// <summary>Bytes a pixel takes - a block's for a compressed format.</summary>
    public int SizeInBytes => FormatHelper.SizeOfInBytes(Value);

    /// <summary>The planes the format keeps its channels in: 2 for Y' in one and CbCr in the other (NV12), else 1.
    /// </summary>
    public int PlaneCount => Value switch
    {
        Format.G8_B8R8_2PLANE_420_UNORM or Format.G8_B8R8_2PLANE_422_UNORM or Format.G8_B8R8_2PLANE_444_UNORM
            or Format.G10X6_B10X6R10X6_2PLANE_420_UNORM_3PACK16 or Format.G16_B16R16_2PLANE_420_UNORM => 2,
        Format.G8_B8_R8_3PLANE_420_UNORM or Format.G8_B8_R8_3PLANE_422_UNORM or Format.G8_B8_R8_3PLANE_444_UNORM => 3,
        _ => 1
    };

    /// <summary>Whether the format is compressed: its texels kept in blocks of several, not each alone.</summary>
    public bool IsCompressed => TexelBlocks.Of(Value).Width > 1;

    /// <summary>Whether the format has a depth part.</summary>
    public bool HasDepthFormat() =>
        Value is Format.D16_UNORM or Format.D32_SFLOAT or Format.X8_D24_UNORM_PACK32 or Format.D16_UNORM_S8_UINT
            or Format.D24_UNORM_S8_UINT or Format.D32_SFLOAT_S8_UINT;

    /// <summary>Whether the format has a stencil part.</summary>
    public bool HasStencilFormat() =>
        Value is Format.D16_UNORM_S8_UINT or Format.D24_UNORM_S8_UINT or Format.D32_SFLOAT_S8_UINT or Format.S8_UINT;

    /// <summary>Whether this format is written in the linear color space: a float format holds linear values as they
    /// are, an sRGB format encodes them as they are written. Any other is written in sRGB.</summary>
    public bool SupportsLinearColorSpace =>
        Value is Format.R16G16B16A16_SFLOAT or Format.R32G32B32A32_SFLOAT or Format.B10G11R11_UFLOAT_PACK32
            or Format.R8G8B8A8_SRGB or Format.B8G8R8A8_SRGB or Format.A8B8G8R8_SRGB_PACK32;

    /// <summary>Gray of 8 bits.</summary>
    public static class R8
    {
        /// <summary><see cref="Format.R8_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(Format.R8_UNORM);
    }

    /// <summary>RGB of 8 bits a channel.</summary>
    public static class R8G8B8
    {
        /// <summary><see cref="Format.R8G8B8_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(Format.R8G8B8_UNORM);
    }

    /// <summary>RGBA of 8 bits a channel.</summary>
    public static class R8G8B8A8
    {
        /// <summary><see cref="Format.R8G8B8A8_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(Format.R8G8B8A8_UNORM);
    }

    /// <summary>BGRA of 8 bits a channel.</summary>
    public static class B8G8R8A8
    {
        /// <summary><see cref="Format.B8G8R8A8_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(Format.B8G8R8A8_UNORM);
    }

    /// <summary>RGBA of 16 bits a channel.</summary>
    public static class R16G16B16A16
    {
        /// <summary><see cref="Format.R16G16B16A16_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(Format.R16G16B16A16_UNORM);
    }

    /// <summary>Y'CbCr of 8 bits a channel in two planes - Y' in one, CbCr of each 2 by 2 pixels in the other: NV12,
    /// what video decoders give.</summary>
    public static class G8B8R8TwoPlane420
    {
        /// <summary><see cref="Format.G8_B8R8_2PLANE_420_UNORM"/>.</summary>
        public static readonly SurfaceFormat UNorm = new(Format.G8_B8R8_2PLANE_420_UNORM);
    }

    public static implicit operator Format(SurfaceFormat format) => format.Value;

    public static implicit operator SurfaceFormat(Format format) => new(format);

    public bool Equals(SurfaceFormat other) => Value == other.Value;

    public override bool Equals(object obj) => obj is SurfaceFormat other && Equals(other);

    public override int GetHashCode() => (int)Value;

    public static bool operator ==(SurfaceFormat left, SurfaceFormat right) => left.Value == right.Value;

    public static bool operator !=(SurfaceFormat left, SurfaceFormat right) => left.Value != right.Value;

    public override string ToString() => Value.ToString();
}
