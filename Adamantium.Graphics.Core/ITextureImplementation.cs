using System;
using System.Threading.Tasks;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Core;

/// <summary>A texture on its graphics device: the image the backend makes for it and does its work on.</summary>
public interface ITextureImplementation : IDisposable
{
    IntPtr NativePointer { get; }

    ulong DeviceMemoryBytes { get; }

    /// <summary>Makes the image and its view as the texture's description says.</summary>
    void Create();

    /// <summary>Whether the device makes the smaller levels of a texture of <paramref name="format"/> from the one above.</summary>
    bool CanFillMipmaps(SurfaceFormat format);

    /// <summary>Copies the bytes <paramref name="write"/> puts into <paramref name="regions"/>, or the whole first level.</summary>
    void Upload(ulong size, Action<IntPtr> write, TextureDataRegion[] regions = null);

    /// <summary>Makes each level below the first from the one above.</summary>
    void FillMipmaps();

    /// <summary>Copies the first <paramref name="layers"/> layers of every level into <paramref name="destination"/>.</summary>
    void CopyLayersTo(ITexture destination, uint layers, TextureLayout destinationLayout);

    /// <summary>Takes the whole image to <paramref name="layout"/> and waits for it.</summary>
    void TransitionLayout(TextureLayout layout);

    /// <summary>Copies one layer and mip level of the image into <paramref name="destination"/>.</summary>
    void CopyTo(Image destination, uint layer, uint level);

    /// <summary>As <see cref="CopyTo"/>, without holding the thread where the platform copies no other way.</summary>
    Task CopyToAsync(Image destination, uint layer, uint level)
    {
        CopyTo(destination, layer, level);
        return Task.CompletedTask;
    }

    /// <summary>Frees the memory <see cref="CopyTo"/> keeps for the next copy.</summary>
    void ReleaseReadBackBuffer();

    /// <summary>The implementation of <paramref name="view"/>, a texture viewing this image through a view of its own.</summary>
    ITextureImplementation CreateView(ITexture view);

    /// <summary>The implementation of <paramref name="view"/>, a texture of one mip level of this image.</summary>
    ITextureImplementation CreateLevelView(ITexture view, uint level);
}
