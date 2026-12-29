using System;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Core;

public interface ITexture : INamedObject, IDisposable
{
    TextureDescription Description { get; }
    ITextureImplementation Implementation { get; }
    uint Width { get; }
    uint Height { get; }
    uint Depth { get; }
    SurfaceFormat SurfaceFormat { get; }
    TextureLayout Layout { get; set; }
    ulong TotalSizeInBytes { get; }
    unsafe IntPtr ManagedPointer { get; }
    unsafe void* NativePointer { get; }
    MSAALevel MSAALevel { get; }
    
    TextureAspects ImageAspect { get; }

    /// <summary>The conversion a texture of Y'CbCr is turned to RGB by as it is sampled - through a texture-with-sampler
    /// parameter only; null for any other.</summary>
    YCbCrConversion YCbCrConversion { get; }

    /// <summary>
    /// Gets a value indicating whether this instance is disposed.
    /// </summary>
    /// <value>
    /// <c>true</c> if this instance is disposed; otherwise, <c>false</c>.
    /// </value>
    bool IsDisposed { get; }

    /// <summary>Whether it is disposed, or handed to its device to be freed once the frames in flight are done.</summary>
    bool IsRetired { get; }

    /// <summary>The device memory it holds: its own allocation, or its share of a pooled block.</summary>
    ulong DeviceMemoryBytes { get; }

    /// <summary>
    /// <see cref="GraphicsDevice"/>
    /// </summary>
    IGraphicsDevice GraphicsDevice { get; }

    void Save(string path, ImageFileType fileType);

    /// <summary>Copies the texture to host memory and writes its RAW pixels (native B8G8R8A8 layout, no color swap and
    /// no image encoding) to <paramref name="path"/>. Far faster than <see cref="Save"/> for repeated copies (no
    /// per-frame PNG zlib) - used by the live designer's frame transport, which converts the bytes itself.</summary>
    void SaveRaw(string path);

    /// <summary>The texture as a fresh host-memory image (native B8G8R8A8, no color swap / encode); the caller owns and
    /// disposes it. For off-screen bakes that need CPU pixels (the drag ghost, thumbnails) rather than a file.
    /// <paramref name="layer"/> picks a layer of an array texture, <paramref name="level"/> a mip level.</summary>
    Adamantium.Imaging.Image ToImage(uint layer = 0, uint level = 0);

    /// <summary>As <see cref="ToImage"/>, without holding the thread: the only way in a browser.</summary>
    Task<Image> ToImageAsync(uint layer = 0, uint level = 0);

    /// <summary>Copies the texture into <paramref name="destination"/>, a host-memory image of its size and format the
    /// caller keeps - for a copy every frame, which a fresh image each time would only make slower.</summary>
    void CopyTo(Adamantium.Imaging.Image destination, uint layer = 0, uint level = 0);

    /// <summary>
    /// Occurs when Dispose is called.
    /// </summary>
    event EventHandler<EventArgs> Disposing;

    /// <summary>One mip level of this texture as a texture of its own; it lives as long as this one.</summary>
    ITexture GetLevelTexture(uint level);
}