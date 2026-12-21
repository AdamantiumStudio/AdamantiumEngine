using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Imaging;
using Image = Adamantium.Imaging.Image;
using Color = Adamantium.Mathematics.Color;

namespace Adamantium.Graphics;

public unsafe class Texture : GraphicsResource, ITexture
{
    private static readonly Lazy<ushort[]> LinearOfSrgb16 = new(MakeLinearOfSrgb16);

    private TextureDescription _description;
    private Texture[] _levelTextures;
    private Image _rawImage;

    public TextureDescription Description => _description;

    public ITextureImplementation Implementation { get; private set; }

    public uint Width => _description.Width;

    public uint Height => _description.Height;

    public uint Depth => _description.Depth;

    public SurfaceFormat SurfaceFormat => _description.Format;

    public TextureLayout Layout { get; set; }

    public ulong TotalSizeInBytes { get; private set; }

    public IntPtr ManagedPointer => Implementation?.NativePointer ?? IntPtr.Zero;

    public void* NativePointer => (void*)ManagedPointer;

    public MSAALevel MSAALevel => _description.Samples;

    public TextureAspects ImageAspect => _description.ImageAspect;

    public YCbCrConversion YCbCrConversion => _description.YCbCrConversion;

    public override ulong DeviceMemoryBytes => Implementation?.DeviceMemoryBytes ?? 0;

    protected Texture(IGraphicsDevice device, TextureDescription description, string name = "") : base(device, name)
    {
        _description = description;
        Layout = description.InitialLayout;
        Implementation = GraphicsDevice.CreateTextureImplementation(this);
        Build(() =>
        {
            Create();
            if (description.DesiredImageLayout != description.InitialLayout)
            {
                Implementation.TransitionLayout(description.DesiredImageLayout);
            }
        });
    }

    /// <summary>A texture owning the image <paramref name="implementationOf"/> makes for it.</summary>
    protected Texture(IGraphicsDevice device, TextureDescription description,
        Func<Texture, ITextureImplementation> implementationOf, string name = "") : base(device, name)
    {
        _description = description;
        Layout = description.InitialLayout;
        Build(() =>
        {
            Implementation = implementationOf(this);
            TotalSizeInBytes = OwnedSize(description);
        });
    }

    /// <summary>A texture of an image another owns, reached through what <paramref name="implementationOf"/> makes.</summary>
    protected Texture(IGraphicsDevice device, TextureDescription description, TextureUsage usage,
        Func<Texture, ITextureImplementation> implementationOf, string name = "") : base(device, name)
    {
        _description = description;
        _description.Usage |= TextureUsage.CopyDestination | usage;
        Layout = description.DesiredImageLayout;
        TotalSizeInBytes = CalculateTextureSize(Width, Height, Depth, description.MipLevels, description.Format);
        Build(() => Implementation = implementationOf(this));
    }

    protected Texture(IGraphicsDevice device, Image img, TextureUsage usage, TextureLayout desiredLayout) :
        base(device)
    {
        _description = img.Description;
        _description.Usage |= TextureUsage.CopyDestination | usage;
        _description.DesiredImageLayout = desiredLayout;
        Implementation = GraphicsDevice.CreateTextureImplementation(this);

        CopyDataToImage(img.TotalSizeInBytes, img.DataPointer, Regions(img));
    }

    protected Texture(IGraphicsDevice device, IRawBitmap bitmap, TextureUsage usage, TextureLayout desiredLayout,
        bool withMipmaps = false, bool srgb = false) : base(device)
    {
        _description = bitmap.GetImageDescription();
        if (srgb)
        {
            _description.Format = SrgbOf(_description.Format);
        }

        _description.Usage |= TextureUsage.CopyDestination | usage;
        _description.DesiredImageLayout = desiredLayout;
        Implementation = GraphicsDevice.CreateTextureImplementation(this);

        if (_description.ArrayLayers > 1 || _description.MipLevels > 1 || _description.Depth > 1)
        {
            using var image = Image.From(bitmap);
            if (srgb && _description.Format == TexelFormat.R16G16B16A16_UNORM)
            {
                DecodeSrgb16(new Span<byte>((void*)image.DataPointer, checked((int)image.TotalSizeInBytes)));
            }

            CopyDataToImage(image.TotalSizeInBytes, image.DataPointer, Regions(image));
            return;
        }

        var fillsMipmaps = withMipmaps && CanFillMipmaps(_description);
        if (fillsMipmaps)
        {
            _description.MipLevels = (uint)CountMipLevels((int)_description.Width, (int)_description.Height, 1);
            _description.Usage |= TextureUsage.CopySource;
        }

        var pixels = bitmap.GetRawPixels(0);
        if (srgb && _description.Format == TexelFormat.R16G16B16A16_UNORM)
        {
            pixels = LinearOfSrgb16Pixels(pixels);
        }

        CopyDataToImage((ulong)pixels.Length, pixels);
        if (fillsMipmaps && _description.MipLevels > 1)
        {
            Build(Implementation.FillMipmaps);
        }
    }

    protected Texture(IGraphicsDevice device, ImageDescription description, byte[] data, TextureUsage usage,
        TextureLayout desiredLayout, YCbCrConversion conversion = null) :
        base(device)
    {
        _description = description;
        _description.Usage |= TextureUsage.CopyDestination | usage;
        _description.DesiredImageLayout = desiredLayout;
        _description.YCbCrConversion = conversion;
        Implementation = GraphicsDevice.CreateTextureImplementation(this);

        var fillsMipmaps = _description.MipLevels > 1 && CanFillMipmaps(_description);
        if (fillsMipmaps)
        {
            _description.Usage |= TextureUsage.CopySource;
        }

        CopyDataToImage((ulong)data.Length, data);
        if (fillsMipmaps)
        {
            Build(Implementation.FillMipmaps);
        }
    }

    /// <summary>One texture whose layers are <paramref name="layers"/>, all uploaded in one copy.</summary>
    protected Texture(IGraphicsDevice device, ImageDescription description, IReadOnlyList<byte[]> layers, TextureUsage usage, TextureLayout desiredLayout) :
        base(device)
    {
        _description = description;
        _description.Usage |= TextureUsage.CopyDestination | usage;
        _description.DesiredImageLayout = desiredLayout;
        Implementation = GraphicsDevice.CreateTextureImplementation(this);

        var layerSize = (ulong)layers[0].Length;
        var regions = new TextureDataRegion[layers.Count];
        for (var i = 0; i < layers.Count; i++)
        {
            regions[i] = new TextureDataRegion(layerSize * (ulong)i, (uint)i, 0, _description.Width,
                _description.Height, 1);
        }

        Build(() =>
        {
            RefusePlanes("made of layers");
            Create();
            Implementation.Upload(layerSize * (ulong)layers.Count, mapped =>
            {
                for (var i = 0; i < layers.Count; i++)
                {
                    fixed (byte* layer = layers[i])
                    {
                        System.Buffer.MemoryCopy(layer, (byte*)mapped + layerSize * (ulong)i, layerSize, layerSize);
                    }
                }
            }, regions);
        });
    }

    private bool CanFillMipmaps(TextureDescription picture)
    {
        return picture.Dimension == TextureDimension.Texture2D && picture.ArrayLayers == 1 && picture.Depth == 1
               && _description.DesiredImageLayout == TextureLayout.ShaderRead
               && Implementation.CanFillMipmaps(picture.Format);
    }

    private static TextureDataRegion[] Regions(Image image)
    {
        var description = image.Description;
        var volume = description.Dimension == TextureDimension.Texture3D;
        var layers = volume ? 1 : (int)description.ArraySize;
        var regions = new TextureDataRegion[layers * description.MipLevels];
        for (var layer = 0; layer < layers; layer++)
        {
            for (var level = 0; level < description.MipLevels; level++)
            {
                var buffer = image.GetPixelBuffer(layer, 0, level);
                regions[layer * description.MipLevels + level] = new TextureDataRegion(
                    (ulong)(buffer.DataPointer - image.DataPointer), (uint)layer, (uint)level, buffer.Width,
                    buffer.Height, volume ? Math.Max(1, description.Depth >> level) : 1);
            }
        }

        return regions;
    }

    private void CopyDataToImage(ulong totalSizeInBytes, byte[] pixels)
    {
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            CopyDataToImage(totalSizeInBytes, handle.AddrOfPinnedObject());
        }
        finally
        {
            handle.Free();
        }
    }

    private void CopyDataToImage(ulong totalSizeInBytes, IntPtr pointerToPixelData, TextureDataRegion[] regions = null)
    {
        Build(() =>
        {
            if (regions != null)
            {
                RefusePlanes("made of a picture's regions");
            }

            CheckPlanes(_description, totalSizeInBytes);
            Create();
            Implementation.Upload(totalSizeInBytes,
                mapped => System.Buffer.MemoryCopy(pointerToPixelData.ToPointer(), mapped.ToPointer(), totalSizeInBytes,
                    totalSizeInBytes), regions);
        });
    }

    private void Create()
    {
        Implementation.Create();
        TotalSizeInBytes = OwnedSize(_description);
    }

    private void Build(Action build)
    {
        try
        {
            build();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>The bytes NV12 pixels of <paramref name="width"/>×<paramref name="height"/> take: Y', then CbCr.</summary>
    protected static ulong Nv12Size(uint width, uint height) => (ulong)width * height * 3 / 2;

    private static ulong Nv12Size(TextureDescription description) => Nv12Size(description.Width, description.Height);

    private static void CheckPlanes(TextureDescription description, ulong given)
    {
        if (((SurfaceFormat)description.Format).PlaneCount == 1)
        {
            return;
        }

        if (description.Format != TexelFormat.G8_B8R8_2PLANE_420_UNORM || description.ArrayLayers > 1
                                                                  || description.MipLevels > 1)
        {
            throw new NotSupportedException(
                $"Pixels of {description.Format} are not uploaded; of planes, those of one NV12 picture are.");
        }

        if (given < Nv12Size(description))
        {
            throw new ArgumentException(
                $"An NV12 picture of {description.Width}×{description.Height} is {Nv12Size(description)} bytes, Y' then " +
                $"CbCr; {given} are given.");
        }
    }

    private void RefusePlanes(string what)
    {
        if (SurfaceFormat.PlaneCount > 1)
        {
            throw new NotSupportedException($"A texture of {SurfaceFormat.Value} is not {what}: its planes are not.");
        }
    }

    /// <summary>One mip level as a shader-read-only texture of its own, disposed with this texture.</summary>
    public Texture GetLevelTexture(uint level)
    {
        var levels = Math.Max(1u, _description.MipLevels);
        if (level >= levels) level = levels - 1;

        _levelTextures ??= new Texture[levels];
        if (_levelTextures[level] is not { IsDisposed: false })
        {
            _levelTextures[level] = new LevelTexture(this, level);
        }

        return _levelTextures[level];
    }

    public static uint CalculateMipLevels(int width, int height, MipMapCount mipLevels)
    {
        return CalculateMipLevels(width, height, 1, mipLevels);
    }

    public static uint CalculateMipLevels(int width, int height, int depth, MipMapCount mipLevels)
    {
        var maxMipLevels = CountMipLevels(width, height, depth);
        if (mipLevels > 1 && maxMipLevels > mipLevels)
        {
            throw new InvalidOperationException($"MipLevels must be <= {maxMipLevels}");
        }
        return mipLevels;
    }

    public static int CountMipLevels(int width, int height, int depth)
    {
        var max = Math.Max(Math.Max(width, height), depth);
        var levels = (int)(Math.Floor(Math.Log2(max)) + 1);
        return levels;
    }

    /// <summary>
    /// Creates a new texture with the specified generic texture description.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device.</param>
    /// <param name="description">The description.</param>
    /// <param name="name">The texture's name, for debugging.</param>
    /// <returns>A Texture instance, either a RenderTarget or DepthStencilBuffer or Texture, depending on Binding flags.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="graphicsDevice"/> is null.</exception>
    public static Texture New(IGraphicsDevice graphicsDevice, TextureDescription description, string name = "")
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);

        if (description.Usage.HasFlag(TextureUsage.ColorTarget))
        {
            return new RenderTarget(graphicsDevice, description, name);
        }
        else if (description.Usage.HasFlag(TextureUsage.DepthStencilTarget))
        {
            return new DepthStencilBuffer(graphicsDevice, description, name);
        }
        else
        {
            return new Texture(graphicsDevice, description, name);
        }
    }

    public static Texture CreateFrom(
        IGraphicsDevice graphicsDevice,
        TextureDescription description,
        byte[] pixelData,
        TextureUsage usage = TextureUsage.Sampled,
        TextureLayout desiredLayout = TextureLayout.ShaderRead)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);

        return new Texture(graphicsDevice, description, pixelData, usage, desiredLayout, description.YCbCrConversion);
    }

    /// <summary>One texture whose ARRAY LAYERS are <paramref name="layers"/> (all of the same size), uploaded in a single
    /// staging buffer and a single copy. The shader picks a layer, so nothing is uploaded again to show another one.</summary>
    public static Texture CreateArrayFrom(
        IGraphicsDevice graphicsDevice,
        TextureDescription description,
        IReadOnlyList<byte[]> layers,
        TextureUsage usage = TextureUsage.Sampled,
        TextureLayout desiredLayout = TextureLayout.ShaderRead)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(layers);
        if (layers.Count == 0) throw new ArgumentException("An array texture needs at least one layer.", nameof(layers));

        return new Texture(graphicsDevice, description, layers, usage | description.Usage, desiredLayout);
    }

    /// <summary>A texture of an image another owns, reached through what <paramref name="implementationOf"/> makes.</summary>
    public static Texture CreateFrom(
        IGraphicsDevice graphicsDevice,
        TextureDescription description,
        Func<Texture, ITextureImplementation> implementationOf,
        TextureUsage usage = TextureUsage.Sampled,
        string name = "")
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);

        return new Texture(graphicsDevice, description, usage, implementationOf, name);
    }

    /// <summary>
    /// Loads a texture from a stream.
    /// </summary>
    /// <param name="device">The <see cref="IGraphicsDevice"/>.</param>
    /// <param name="stream">The stream to load the texture from.</param>
    /// <param name="usage">Texture flags</param>
    /// <param name="initialLayout">Resource usage</param>
    /// <returns>A <see cref="Texture"/></returns>
    public static Texture Load(IGraphicsDevice device, Stream stream, TextureUsage usage = TextureUsage.Sampled, TextureLayout initialLayout = TextureLayout.ShaderRead)
    {
        var image = BitmapLoader.Load(stream);
        return new Texture(device, image, usage, initialLayout);
    }

    /// <summary>A picture read from <paramref name="stream"/> as a texture a scene samples, as
    /// <paramref name="options"/> say: in its color space, with its mip levels made on the GPU or not.</summary>
    public static Texture Load(IGraphicsDevice device, Stream stream, TextureLoadOptions options)
    {
        var image = BitmapLoader.Load(stream);
        return new Texture(device, image, TextureUsage.Sampled, TextureLayout.ShaderRead,
            options.GenerateMipmaps, options.ColorSpace == TextureColorSpace.Srgb);
    }

    /// <summary>A picture read from <paramref name="filePath"/> as a texture a scene samples, as
    /// <paramref name="options"/> say.</summary>
    public static Texture Load(IGraphicsDevice device, string filePath, TextureLoadOptions options)
    {
        var image = BitmapLoader.Load(filePath);
        return new Texture(device, image, TextureUsage.Sampled, TextureLayout.ShaderRead,
            options.GenerateMipmaps, options.ColorSpace == TextureColorSpace.Srgb);
    }

    private static byte[] LinearOfSrgb16Pixels(byte[] pixels)
    {
        var decoded = (byte[])pixels.Clone();
        DecodeSrgb16(decoded);
        return decoded;
    }

    private static void DecodeSrgb16(Span<byte> pixels)
    {
        var table = LinearOfSrgb16.Value;
        var values = MemoryMarshal.Cast<byte, ushort>(pixels);
        for (var i = 0; i < values.Length; i++)
        {
            if (i % 4 != 3)
            {
                values[i] = table[values[i]];
            }
        }
    }

    private static ushort[] MakeLinearOfSrgb16()
    {
        var table = new ushort[65536];
        for (var i = 0; i < table.Length; i++)
        {
            table[i] = (ushort)MathF.Round(Color.ToLinear(i / 65535f) * 65535f);
        }

        return table;
    }

    private static TexelFormat SrgbOf(TexelFormat format) => format switch
    {
        TexelFormat.R8_UNORM => TexelFormat.R8_SRGB,
        TexelFormat.R8G8_UNORM => TexelFormat.R8G8_SRGB,
        TexelFormat.R8G8B8_UNORM => TexelFormat.R8G8B8_SRGB,
        TexelFormat.B8G8R8_UNORM => TexelFormat.B8G8R8_SRGB,
        TexelFormat.R8G8B8A8_UNORM => TexelFormat.R8G8B8A8_SRGB,
        TexelFormat.B8G8R8A8_UNORM => TexelFormat.B8G8R8A8_SRGB,
        TexelFormat.A8B8G8R8_UNORM_PACK32 => TexelFormat.A8B8G8R8_SRGB_PACK32,
        TexelFormat.BC1_RGB_UNORM_BLOCK => TexelFormat.BC1_RGB_SRGB_BLOCK,
        TexelFormat.BC1_RGBA_UNORM_BLOCK => TexelFormat.BC1_RGBA_SRGB_BLOCK,
        TexelFormat.BC2_UNORM_BLOCK => TexelFormat.BC2_SRGB_BLOCK,
        TexelFormat.BC3_UNORM_BLOCK => TexelFormat.BC3_SRGB_BLOCK,
        TexelFormat.BC7_UNORM_BLOCK => TexelFormat.BC7_SRGB_BLOCK,
        _ => format
    };

    /// <summary>
    /// Loads a texture from a file.
    /// </summary>
    /// <param name="device">Specify the <see cref="IGraphicsDevice"/> used to load and create a texture from a file.</param>
    /// <param name="filePath">The file to load the texture from.</param>
    /// <param name="usage">Resource usage</param>
    /// <param name="layout">Desired image layout</param>
    /// <returns>A <see cref="Texture"/></returns>
    public static Texture Load(IGraphicsDevice device, String filePath, TextureUsage usage = TextureUsage.Sampled, TextureLayout layout = TextureLayout.ShaderRead)
    {
        var rawBitmap = BitmapLoader.Load(filePath);
        try
        {
            return new Texture(device, rawBitmap, usage, layout);
        }
        catch (Exception exception)
        {
            Serilog.Log.Logger.Error(exception, "A texture could not be made from a bitmap");
            throw;
        }
    }

    public void Save(string path, ImageFileType fileType)
    {
        var img = Image.New2D(Width, Height, 1, _description.Format);
        CopyTo(img);
        img.Save(path, fileType);
    }

    /// <summary>Writes the texture's bytes as they are to <paramref name="path"/>, no swap, no encoding.</summary>
    public void SaveRaw(string path)
    {
        if (_rawImage == null || _rawImage.Description.Width != Width || _rawImage.Description.Height != Height)
        {
            _rawImage?.Dispose();
            _rawImage = ToDispose(Image.New2D(Width, Height, 1, _description.Format));
        }
        CopyTo(_rawImage);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        fs.Write(new ReadOnlySpan<byte>((void*)_rawImage.DataPointer, (int)_rawImage.TotalSizeInBytes));
    }

    public Image ToImage(uint layer = 0, uint level = 0)
    {
        if (level >= _description.MipLevels)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level,
                $"The texture has {_description.MipLevels} mip levels.");
        }

        var img = Image.New2D(Math.Max(1, Width >> (int)level), Math.Max(1, Height >> (int)level), 1, _description.Format);
        CopyTo(img, layer, level);
        Implementation.ReleaseReadBackBuffer();
        return img;
    }

    public void CopyTo(Image destination, uint layer = 0, uint level = 0)
    {
        RefusePlanes("read back");
        Implementation.CopyTo(destination, layer, level);
    }

    protected override void Dispose(bool disposeManaged)
    {
        if (_levelTextures != null)
        {
            foreach (var levelTexture in _levelTextures)
            {
                levelTexture?.Dispose();
            }

            _levelTextures = null;
        }

        Implementation?.Dispose();
        base.Dispose(disposeManaged);
    }

    private static ulong OwnedSize(TextureDescription description) =>
        CalculateTextureSize(description.Width, description.Height, description.Depth, description.MipLevels,
            description.Format)
        * (description.Dimension == TextureDimension.Texture3D ? 1 : Math.Max(1, description.ArrayLayers));

    static ulong CalculateTextureSize(uint width, uint height, uint depth, uint mipLevels, SurfaceFormat format)
    {
        ulong totalSize = 0;

        for (uint level = 0; level < mipLevels; level++)
        {
            uint mipWidth = Math.Max(1u, width >> (int)level);
            uint mipHeight = Math.Max(1u, height >> (int)level);
            uint mipDepth = Math.Max(1u, depth >> (int)level);

            totalSize += (ulong)format.SizeInBytesOf(mipWidth, mipHeight) * mipDepth;
        }

        return totalSize;
    }
}
