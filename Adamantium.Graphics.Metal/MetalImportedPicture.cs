using System;
using Adamantium.Imaging;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>A picture in an IOSurface - a video frame of VideoToolbox, a page of Chromium - which the card reads where it
/// lies: BGRA, or NV12 in its two planes.</summary>
internal sealed class MetalImportedPicture : IDisposable
{
    private readonly MetalMainGraphicsDevice _main;

    /// <summary><paramref name="surface"/> is to stay whole until this is disposed, and this until the card is done with
    /// the copies out of it.</summary>
    /// <exception cref="NotSupportedException">It holds no picture of <paramref name="format"/>.</exception>
    public MetalImportedPicture(MetalMainGraphicsDevice main, IntPtr surface, SurfaceFormat format)
    {
        _main = main;
        if (surface == IntPtr.Zero)
        {
            throw new ArgumentException("No IOSurface is given.", nameof(surface));
        }

        // Metal ends the process over a texture that does not fit the surface.
        var held = IOSurfaceInterop.GetPixelFormat(surface);
        var isHeld = format.PlaneCount > 1
            ? held is IOSurfaceInterop.Nv12Limited or IOSurfaceInterop.Nv12Full
            : held == IOSurfaceInterop.Bgra;
        if (!CanTake(format) || !isHeld)
        {
            throw new NotSupportedException($"An IOSurface of format {held:x} is not copied as {format}.");
        }

        Width = (uint)IOSurfaceInterop.GetWidth(surface);
        Height = (uint)IOSurfaceInterop.GetHeight(surface);
        if (format.PlaneCount == 1)
        {
            Image = Open(surface, 0, format.MetalFormat(), Width, Height);
            return;
        }

        Image = Open(surface, 0, MetalTextureImplementation.LumaFormat, Width, Height);
        try
        {
            Chroma = Open(surface, 1, MetalTextureImplementation.ChromaFormat, (Width + 1) / 2, (Height + 1) / 2);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public uint Width { get; }

    public uint Height { get; }

    /// <summary>The picture; of NV12 its Y' alone.</summary>
    public MetalTexture Image { get; }

    /// <summary>The CbCr of NV12, one texel to 2 by 2 pixels; no other picture has it.</summary>
    public MetalTexture Chroma { get; }

    /// <summary>Whether a picture of <paramref name="format"/> is taken from an IOSurface.</summary>
    public static bool CanTake(SurfaceFormat format) => format.Value is PixelFormat.B8G8R8A8_UNORM
        or PixelFormat.B8G8R8A8_SRGB or PixelFormat.G8_B8R8_2PLANE_420_UNORM;

    /// <summary>Lets go of the surface at once: the copies out of it are done by then.</summary>
    public void Dispose()
    {
        LetGoOf(Image);
        if (Chroma != null)
        {
            LetGoOf(Chroma);
        }

        // The list holds what is taken off it until told.
        _main.Residency.Commit();
    }

    private void LetGoOf(MetalTexture texture)
    {
        _main.Residency.Remove(texture);
        texture.Dispose();
    }

    private MetalTexture Open(IntPtr surface, ulong plane, MetalPixelFormat format, uint width, uint height)
    {
        // What Metal makes on the way it leaves to a pool, which threads of .NET have none of.
        using var pool = AutoreleasePool.Create();
        using var descriptor = new TextureDescriptor
        {
            TextureType = TextureType._2D, PixelFormat = format, Width = width, Height = height,
            StorageMode = StorageMode.Shared, Usage = MetalTextureUsage.ShaderRead
        };
        var texture = _main.Device.NewTexture(descriptor, surface, plane) ??
                      throw new NotSupportedException($"Metal reads no {width}x{height} of {format} from this IOSurface.");
        _main.Residency.Add(texture);
        return texture;
    }
}
