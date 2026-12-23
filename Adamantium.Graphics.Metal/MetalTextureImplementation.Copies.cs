using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

internal sealed partial class MetalTextureImplementation
{
    /// <summary>A copy out of a buffer begins at a whole texel, of 16 bytes at the most.</summary>
    public const ulong TexelAlignment = 16;

    public void Upload(ulong size, Action<IntPtr> write, TextureDataRegion[] regions = null)
    {
        regions ??= [new TextureDataRegion(0, 0, 0, Description.Width, Math.Max(1u, Description.Height),
            Math.Max(1u, Description.Depth))];
        var staging = _main.AllocateMemory(Math.Max(size, 1));
        _main.Asides.RunWith(staging, commands =>
        {
            write((IntPtr)staging.Contents);
            var copies = commands.OpenCompute();
            foreach (var region in regions)
            {
                Copy(copies, staging.Handle, region.Offset, region.Layer, region.Level, default,
                    new MetalSize { Width = region.Width, Height = region.Height, Depth = region.Depth });
            }
        });
        _texture.Layout = Description.DesiredImageLayout;
    }

    /// <summary>Writes <paramref name="regions"/> after what was committed and ahead of the frame being recorded.</summary>
    public unsafe void Write(IReadOnlyList<TextureRegionUpdate> regions)
    {
        var size = 0ul;
        foreach (var region in regions)
        {
            size += RoomOf(region);
        }

        var staging = _main.AllocateMemory(Math.Max(size, 1));
        _main.Asides.RunWith(staging, commands =>
        {
            var copies = commands.OpenCompute();
            var offset = 0ul;
            foreach (var region in regions)
            {
                region.Pixels.Span.CopyTo(new Span<byte>((byte*)staging.Contents + offset, region.Pixels.Length));
                Write(copies, region, staging.Handle, offset);
                offset += RoomOf(region);
            }
        });
    }

    /// <summary>Copies the pixels of one rectangle, laid at <paramref name="offset"/> of a buffer.</summary>
    public void Write(ComputeCommandEncoder copies, in TextureRegionUpdate region, Adamantium.Metal.Buffer pixels,
        ulong offset) => Copy(copies, pixels, offset, region.Layer, region.Level,
        new Origin { X = (ulong)region.X, Y = (ulong)region.Y },
        new MetalSize { Width = region.Width, Height = region.Height, Depth = 1 });

    /// <summary>Copies the first level from a buffer that holds it, row after row and slice after slice.</summary>
    public void Fill(ComputeCommandEncoder copies, Adamantium.Metal.Buffer texels) => Copy(copies, texels, 0, 0, 0,
        default, new MetalSize
        {
            Width = Description.Width, Height = Math.Max(1u, Description.Height),
            Depth = IsVolume ? Math.Max(1u, Description.Depth) : 1
        });

    /// <summary>Copies <paramref name="regions"/> of <paramref name="picture"/>, inside it and this texture, to the same
    /// places.</summary>
    public void CopyFrom(MetalImportedPicture picture, IReadOnlyList<Rectangle<int>> regions) =>
        _main.Asides.Run(commands =>
        {
            var copies = commands.OpenCompute();
            foreach (var region in regions)
            {
                var origin = new Origin { X = (ulong)region.X, Y = (ulong)region.Y };
                var size = new MetalSize { Width = (ulong)region.Width, Height = (ulong)region.Height, Depth = 1 };
                copies.CopyFromTexture(picture.Image, 0, 0, origin, size, Image, 0, 0, origin);
                if (Chroma != null)
                {
                    copies.CopyFromTexture(picture.Chroma, 0, 0, HalfOf(origin), HalfOf(size), Chroma, 0, 0,
                        HalfOf(origin));
                }
            }
        });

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

        _main.Asides.Run(commands =>
        {
            var copies = commands.OpenCompute();
            copies.CopyFromTexture(Image, 0, 0, destination.Metal.Image, 0, 0, layers, Levels);
            if (Chroma != null)
            {
                copies.CopyFromTexture(Chroma, 0, 0, destination.Metal.Chroma, 0, 0, 1, 1);
            }
        });
        destination.Layout = destinationLayout;
    }

    public void CopyTo(Image destination, uint layer, uint level)
    {
        using var copy = CopyOut(destination, layer, level, out var number);
        _main.Queue.Wait(number);
        Read(copy, destination, number);
    }

    public async Task CopyToAsync(Image destination, uint layer, uint level)
    {
        using var copy = CopyOut(destination, layer, level, out var number);
        await Task.Run(() => _main.Queue.Wait(number));
        Read(copy, destination, number);
    }

    /// <summary>Nothing to do: the memory of a copy goes with it.</summary>
    public void ReleaseReadBackBuffer()
    {
    }

    private static MetalSize HalfOf(MetalSize size) => new() { Width = size.Width / 2, Height = size.Height / 2, Depth = 1 };

    private static Origin HalfOf(Origin origin) => new() { X = origin.X / 2, Y = origin.Y / 2 };

    private static ulong RoomOf(in TextureRegionUpdate region) =>
        ((ulong)region.Pixels.Length + TexelAlignment - 1) / TexelAlignment * TexelAlignment;

    private unsafe void Read(MetalMemory from, Image destination, ulong number)
    {
        if (!_main.Queue.IsDone(number))
        {
            throw new InvalidOperationException($"The graphics card was lost before {_texture.Name} was read.");
        }

        System.Buffer.MemoryCopy((void*)from.Contents, destination.DataPointer.ToPointer(),
            destination.TotalSizeInBytes, from.Size);
    }

    private void Copy(ComputeCommandEncoder copies, Adamantium.Metal.Buffer from, ulong offset, uint layer, uint level,
        Origin origin, MetalSize size)
    {
        if (Chroma != null)
        {
            CopyPlanes(copies, from, offset, origin, size);
            return;
        }

        var format = Description.Format;
        var row = (ulong)format.SizeInBytesOf((uint)size.Width, 1);
        var slice = (ulong)format.SizeInBytesOf((uint)size.Width, (uint)size.Height);
        copies.CopyFromBuffer(from, offset, row, slice, size, Image, layer, level, origin);
    }

    /// <summary>Copies a rectangle of NV12: its Y' rows, then its CbCr rows, which take as many bytes each.</summary>
    private void CopyPlanes(ComputeCommandEncoder copies, Adamantium.Metal.Buffer from, ulong offset, Origin origin,
        MetalSize size)
    {
        var luma = size.Width * size.Height;
        copies.CopyFromBuffer(from, offset, size.Width, luma, size, Image, 0, 0, origin);
        copies.CopyFromBuffer(from, offset + luma, size.Width, luma / 2, HalfOf(size), Chroma, 0, 0, HalfOf(origin));
    }

    /// <summary>Copies one picture into memory of its own; of a volume the first slice, as the other back ends do.</summary>
    private MetalMemory CopyOut(Image destination, uint layer, uint level, out ulong number)
    {
        CheckReadable(layer);
        var (width, height) = (destination.Description.Width, destination.Description.Height);
        var row = (ulong)Description.Format.SizeInBytesOf(width, 1);
        var picture = (ulong)Description.Format.SizeInBytesOf(width, height);
        if (picture > destination.TotalSizeInBytes)
        {
            throw new ArgumentException(
                $"{width}x{height} pixels of {Description.Format} do not fit an image of {destination.Description.Format}.",
                nameof(destination));
        }

        var copy = _main.AllocateMemory(picture);
        number = _main.Asides.Run(commands => commands.OpenCompute().CopyFromTexture(Image, layer, level, default,
            new MetalSize { Width = width, Height = height, Depth = 1 }, copy.Handle, 0, row, picture));
        return copy;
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
        if (format.HasStencilFormat() || format.Value == PixelFormat.X8_D24_UNORM_PACK32 || Chroma != null)
        {
            throw new NotSupportedException($"Metal keeps {format} in another layout and reads none of it back.");
        }
    }
}
