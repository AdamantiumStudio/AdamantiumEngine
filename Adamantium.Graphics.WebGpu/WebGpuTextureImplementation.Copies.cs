using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuTextureImplementation
{
    private const uint RowAlignment = 256;

    public unsafe void Upload(ulong size, Action<IntPtr> write, TextureDataRegion[] regions = null)
    {
        var memory = NativeMemory.Alloc((nuint)size);
        try
        {
            write((IntPtr)memory);
            regions ??= [new TextureDataRegion(0, 0, 0, Description.Width, Math.Max(1u, Description.Height),
                Math.Max(1u, Description.Depth))];
            foreach (var region in regions)
            {
                var length = Description.Format.SizeInBytesOf(region.Width, region.Height) * region.Depth;
                Write(new ReadOnlySpan<byte>((byte*)memory + region.Offset, checked((int)length)), region.Level,
                    new GpuOrigin3D(0, 0, region.Layer), region.Width, region.Height, region.Depth);
            }
        }
        finally
        {
            NativeMemory.Free(memory);
        }

        _texture.Layout = Description.DesiredImageLayout;
    }

    /// <summary>Writes the pixels of one rectangle, ahead of the frame being recorded.</summary>
    public void Write(TextureRegionUpdate region) => Write(region.Pixels.Span, region.Level,
        new GpuOrigin3D((uint)region.X, (uint)region.Y, region.Layer), region.Width, region.Height, 1);

    public void CopyLayersTo(ITexture destination, uint layers, TextureLayout destinationLayout)
    {
        var into = destination.Description;
        if (layers > Layers || layers > Math.Max(1u, into.ArrayLayers))
        {
            throw new ArgumentOutOfRangeException(nameof(layers), layers,
                "More layers than the source or the destination holds.");
        }

        if (into.Format != Description.Format || into.Width != Description.Width ||
            into.Height != Description.Height || Math.Max(1u, into.MipLevels) < Levels)
        {
            throw new ArgumentException("The destination has another format or size, or fewer levels.",
                nameof(destination));
        }

        var encoder = _main.Device.CreateCommandEncoder();
        for (var level = 0u; level < Levels; level++)
        {
            var (width, height) = CopySizeOf(Description.Width >> (int)level, Description.Height >> (int)level);
            encoder.CopyTextureToTexture(new GpuTexelCopyTextureInfo { Texture = Image, MipLevel = level },
                new GpuTexelCopyTextureInfo { Texture = destination.WebGpu.Image, MipLevel = level },
                new GpuExtent3D(width, height, layers));
        }

        _main.Device.Queue.Submit(encoder.Finish());
        destination.Layout = destinationLayout;
    }

    public void CopyTo(Image destination, uint layer, uint level) => throw new NotSupportedException(
        "A browser reads a texture back only without holding the thread: use ToImageAsync.");

    public async Task CopyToAsync(Image destination, uint layer, uint level)
    {
        CheckReadable(layer);
        var (width, height) = (destination.Description.Width, destination.Description.Height);
        var rowBytes = (uint)Description.Format.SizeInBytesOf(width, 1);
        var rows = (uint)(Description.Format.SizeInBytesOf(width, height) / rowBytes);
        var stride = (rowBytes + RowAlignment - 1) / RowAlignment * RowAlignment;
        var (copyWidth, copyHeight) = CopySizeOf(width, height);
        using var copy = _main.CreateReadBackBuffer((ulong)stride * rows);
        var encoder = _main.Device.CreateCommandEncoder();
        encoder.CopyTextureToBuffer(
            new GpuTexelCopyTextureInfo
            {
                Texture = Image, MipLevel = _firstLevel + level, Origin = new GpuOrigin3D(0, 0, layer)
            },
            new GpuTexelCopyBufferInfo { Buffer = copy.Handle, BytesPerRow = stride, RowsPerImage = rows },
            new GpuExtent3D(copyWidth, copyHeight));
        _main.Device.Queue.Submit(encoder.Finish());
        await copy.Handle.MapAsync(GpuMapMode.Read);
        ReadRows(copy.Handle, destination, (int)rowBytes, rows, stride);
    }

    private static unsafe void ReadRows(GpuBuffer from, Image destination, int rowBytes, uint rows, uint stride)
    {
        var bytes = new byte[stride * rows];
        from.ReadMappedRange(bytes);
        for (var row = 0u; row < rows; row++)
        {
            var target = new Span<byte>((byte*)destination.DataPointer + row * rowBytes, rowBytes);
            bytes.AsSpan((int)(row * stride), rowBytes).CopyTo(target);
        }
    }

    private void Write(ReadOnlySpan<byte> pixels, uint level, GpuOrigin3D origin, uint width, uint height, uint depth)
    {
        var rowBytes = (uint)Description.Format.SizeInBytesOf(width, 1);
        var rows = (uint)(Description.Format.SizeInBytesOf(width, height) / rowBytes);
        var (copyWidth, copyHeight) = CopySizeOf(width, height);
        _main.Device.Queue.WriteTexture(
            new GpuTexelCopyTextureInfo { Texture = Image, MipLevel = level, Origin = origin }, pixels,
            new GpuTexelCopyBufferLayout { BytesPerRow = rowBytes, RowsPerImage = rows },
            new GpuExtent3D(copyWidth, copyHeight, depth));
    }

    private void CheckReadable(uint layer)
    {
        if (Description.Samples != MSAALevel.None)
        {
            throw new NotSupportedException("A texture of many samples is read through the one it resolves into.");
        }

        if (layer >= Layers)
        {
            throw new ArgumentOutOfRangeException(nameof(layer), layer, $"The texture has {Layers} layers.");
        }

        var format = Description.Format;
        if (format.HasStencilFormat() || format.Value == PixelFormat.X8_D24_UNORM_PACK32)
        {
            throw new NotSupportedException($"WebGPU reads no texture of {format} back; one of D32_SFLOAT it does.");
        }
    }

    private (uint Width, uint Height) CopySizeOf(uint width, uint height)
    {
        var format = Description.Format;
        width = Math.Max(1u, width);
        height = Math.Max(1u, height);
        if (!format.IsCompressed)
        {
            return (width, height);
        }

        // A small level of a compressed texture is copied in whole blocks, past its own edge.
        var block = SizeOfBlock(format);
        return ((width + block.Width - 1) / block.Width * block.Width,
            (height + block.Height - 1) / block.Height * block.Height);
    }

    private static (uint Width, uint Height) SizeOfBlock(SurfaceFormat format)
    {
        var texel = format.SizeInBytesOf(1, 1);
        var width = 1u;
        while (format.SizeInBytesOf(width + 1, 1) == texel) width++;
        var height = 1u;
        while (format.SizeInBytesOf(1, height + 1) == texel) height++;
        return (width, height);
    }
}
