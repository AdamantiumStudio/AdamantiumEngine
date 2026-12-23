using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>A texture's image on Metal: the image, the views shaders read it through, the copies into and out of it.</summary>
internal sealed partial class MetalTextureImplementation : ITextureImplementation
{
    public const uint CubeFaces = 6;

    public const MetalPixelFormat LumaFormat = MetalPixelFormat.R8Unorm;

    public const MetalPixelFormat ChromaFormat = MetalPixelFormat.RG8Unorm;

    private readonly Lock _sync = new();
    private readonly MetalMainGraphicsDevice _main;
    private readonly ITexture _texture;
    private readonly bool _ownsImage;
    private readonly Dictionary<TextureType, (MetalTexture View, ResourceID Id)> _views = [];
    private ResourceID _id;
    private TextureType _type;

    public MetalTextureImplementation(MetalMainGraphicsDevice main, ITexture texture) : this(main, texture, true)
    {
    }

    private MetalTextureImplementation(MetalMainGraphicsDevice main, ITexture texture, bool ownsImage)
    {
        _main = main;
        _texture = texture;
        _ownsImage = ownsImage;
    }

    /// <summary>A texture of a window's layer, whose image is another each frame (<see cref="ReplaceImage"/>).</summary>
    public static MetalTextureImplementation OfLayer(MetalMainGraphicsDevice main, ITexture texture, bool isOpaque) =>
        new(main, texture, false) { IsOpaque = isOpaque };

    /// <summary>The texels; of a texture of NV12 its Y' alone.</summary>
    public MetalTexture Image { get; private set; }

    /// <summary>The CbCr of a texture of NV12, one texel to 2 by 2 pixels; no other texture has it.</summary>
    public MetalTexture Chroma { get; private set; }

    /// <summary>What a shader that samples NV12 is given to read its CbCr.</summary>
    public ResourceID ChromaId { get; private set; }

    /// <summary>Whether a picture drawn over it leaves its own alpha out: nothing below shows through.</summary>
    public bool IsOpaque { get; private init; }

    public bool SharesImageOfAnotherTexture => !_ownsImage;

    public IntPtr NativePointer => Image == null ? IntPtr.Zero : (IntPtr)Image.NativePointer;

    public ulong DeviceMemoryBytes { get; private set; }

    private TextureDescription Description => _texture.Description;

    private uint Layers => Math.Max(1u, Description.ArrayLayers);

    private uint Levels => Math.Max(1u, Description.MipLevels);

    private bool IsVolume => Description.Dimension == TextureDimension.Texture3D;

    public void Create()
    {
        if (Image != null)
        {
            throw new InvalidOperationException("The texture's image is made already.");
        }

        if (_main.TakeRefusal())
        {
            throw new OutOfDeviceMemoryException("Out of GPU memory: a texture refused on purpose (RefuseMemory)");
        }

        CheckSupported();
        if (Description.Format.PlaneCount == 1)
        {
            TakeImage(CreateImage(Description.Format.MetalFormat(), Description.Width, Math.Max(1u, Description.Height)));
            return;
        }

        TakeImage(CreateImage(LumaFormat, Description.Width, Description.Height));
        try
        {
            TakeChroma(CreateImage(ChromaFormat, Description.Width / 2, Description.Height / 2));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public bool CanFillMipmaps(SurfaceFormat format) => format.IsDrawnAndFiltered();

    public void FillMipmaps() => _main.Asides.Run(FillMipmaps);

    /// <summary>Makes each level below the first from the one above, as <paramref name="commands"/> record.</summary>
    public void FillMipmaps(MetalCommands commands)
    {
        if (!CanFillMipmaps(Description.Format))
        {
            throw new NotSupportedException($"Metal makes no smaller levels of {Description.Format}.");
        }

        commands.OpenCompute().GenerateMipmapsForTexture(Image);
    }

    /// <summary>What a shader that declares a texture of <paramref name="type"/> is given to read this one.</summary>
    public ResourceID GetId(TextureType type)
    {
        if (type == _type)
        {
            return _id;
        }

        if (GetFamily(type) != GetFamily(_type))
        {
            throw new NotSupportedException($"{_texture.Name} is a {_type}, which Metal does not read as a {type}.");
        }

        lock (_sync)
        {
            if (!_views.TryGetValue(type, out var made))
            {
                var slices = type is TextureType._2D or TextureType._1D ? 1ul
                    : type == TextureType.Cube ? CubeFaces : Layers;
                var view = Image.NewTextureView(Image.PixelFormat, type, new NSRange { Length = Image.MipmapLevelCount },
                               new NSRange { Length = slices }) ??
                           throw new NotSupportedException($"Metal does not read {_texture.Name} as a {type}.");
                made = (view, view.GpuResourceID);
                _views.Add(type, made);
            }

            return made.Id;
        }
    }

    public void TransitionLayout(TextureLayout layout) => _texture.Layout = layout;

    public ITextureImplementation CreateView(ITexture view)
    {
        var made = new MetalTextureImplementation(_main, view, false);
        made.TakeImage(Image.NewTextureView(Image.PixelFormat));
        if (Chroma != null)
        {
            made.TakeChroma(Chroma.NewTextureView(Chroma.PixelFormat));
        }

        return made;
    }

    public ITextureImplementation CreateLevelView(ITexture view, uint level)
    {
        var made = new MetalTextureImplementation(_main, view, false);
        made.TakeImage(Image.NewTextureView(Image.PixelFormat, Image.TextureType,
            new NSRange { Location = level, Length = 1 }, new NSRange { Length = Layers }));

        // NV12 has one level alone.
        if (Chroma != null)
        {
            made.TakeChroma(Chroma.NewTextureView(Chroma.PixelFormat));
        }

        return made;
    }

    /// <summary>Takes the image the layer gave for this frame, retained by the caller for this texture.</summary>
    public void ReplaceImage(MetalTexture image)
    {
        LetGoOfImage();
        TakeImage(image);
    }

    public void Dispose()
    {
        LetGoOfImage();
        DeviceMemoryBytes = 0;
    }

    private static TextureType GetType(TextureDescription description)
    {
        var isArray = description.ArrayLayers > 1;
        return description.Dimension switch
        {
            TextureDimension.Texture1D => isArray ? TextureType._1DArray : TextureType._1D,
            TextureDimension.Texture3D => TextureType._3D,
            TextureDimension.TextureCube => description.ArrayLayers > CubeFaces
                ? TextureType.CubeArray
                : TextureType.Cube,
            _ when description.Samples != MSAALevel.None => isArray
                ? TextureType._2DMultisampleArray
                : TextureType._2DMultisample,
            _ => isArray ? TextureType._2DArray : TextureType._2D
        };
    }

    /// <summary>The type without layers that stands for all Metal reads as one another; for any other it ends the
    /// process.</summary>
    private static TextureType GetFamily(TextureType type) => type switch
    {
        TextureType._1DArray => TextureType._1D,
        TextureType._2DArray or TextureType.Cube or TextureType.CubeArray => TextureType._2D,
        TextureType._2DMultisampleArray => TextureType._2DMultisample,
        _ => type
    };

    private static MetalTextureUsage GetUsage(TextureDescription description)
    {
        var usage = MetalTextureUsage.ShaderRead;
        var asked = description.Usage;
        if (asked.HasFlag(TextureUsage.Storage) && !description.Format.IsCompressed)
        {
            usage |= MetalTextureUsage.ShaderWrite;
        }

        // Copies that scale are made by drawing: Metal has no scaling copy.
        var isDrawn = asked.HasFlag(TextureUsage.CopyDestination) && description.Dimension == TextureDimension.Texture2D &&
                      description.Format.IsDrawnAndFiltered();
        if (isDrawn || (asked & (TextureUsage.ColorTarget | TextureUsage.DepthStencilTarget)) != 0)
        {
            usage |= MetalTextureUsage.RenderTarget;
        }

        return usage;
    }

    private MetalTexture CreateImage(MetalPixelFormat format, uint width, uint height)
    {
        using var descriptor = new TextureDescriptor
        {
            TextureType = GetType(Description),
            PixelFormat = format,
            Width = width,
            Height = height,
            Depth = IsVolume ? Math.Max(1u, Description.Depth) : 1,
            MipmapLevelCount = Levels,
            SampleCount = (ulong)Description.Samples,

            // Metal counts cubes, not their faces.
            ArrayLength = Description.Dimension == TextureDimension.TextureCube ? Layers / CubeFaces : Layers,
            StorageMode = StorageMode.Private,
            Usage = GetUsage(Description)
        };
        var image = _main.Device.NewTexture(descriptor) ??
                    throw new OutOfDeviceMemoryException($"Out of GPU memory: {_texture.Name} of " +
                                                         $"{Description.Width}x{Description.Height} {Description.Format}");
        if (_texture.Name is { Length: > 0 } name)
        {
            image.Label = name;
        }

        _main.Residency.Add(image);
        DeviceMemoryBytes += image.AllocatedSize;
        return image;
    }

    private void CheckSupported()
    {
        // Metal ends the process over a texture past its limits.
        var card = _main.GraphicsAdapter;
        var side = IsVolume ? MetalGraphicsAdapter.LargestVolumeSide : card.MaxTextureDimension2D;
        var longest = Math.Max(Description.Width, Math.Max(Description.Height, IsVolume ? Description.Depth : 1));
        if (Description.Width == 0)
        {
            throw new ArgumentException($"{_texture.Name} is made with no width.");
        }

        if (Levels > BitOperations.Log2(longest) + 1)
        {
            throw new ArgumentException(
                $"A texture of {Description.Width}x{Description.Height} has no {Levels} levels.");
        }

        if (Levels > 1 && (Description.Dimension == TextureDimension.Texture1D || Description.Samples != MSAALevel.None))
        {
            throw new NotSupportedException("Metal has one level alone in a texture of one dimension or many samples.");
        }

        if (Description.Dimension == TextureDimension.TextureCube &&
            (Layers % CubeFaces != 0 || Description.Width != Description.Height))
        {
            throw new ArgumentException($"A cube has {CubeFaces} square faces; {_texture.Name} is made of {Layers} " +
                                        $"layers of {Description.Width}x{Description.Height}.");
        }

        if (longest > side)
        {
            throw new NotSupportedException(
                $"A texture of {Description.Width}x{Description.Height} is past this device's {side} a side.");
        }

        if (Layers > card.MaxTextureArrayLayers)
        {
            throw new NotSupportedException(
                $"A texture of {Layers} layers is past this device's {card.MaxTextureArrayLayers}.");
        }

        if (!_main.Device.SupportsTextureSampleCount((ulong)Description.Samples))
        {
            throw new NotSupportedException($"{card.Name} draws with no {Description.Samples} samples a pixel.");
        }

        // Of another format than its conversion, a shader would read planes that are not there.
        var conversion = Description.YCbCrConversion;
        if (conversion == null ? Description.Format.PlaneCount > 1 : conversion.Format != Description.Format)
        {
            throw new ArgumentException($"{_texture.Name} of {Description.Format} is made with a Y'CbCr conversion of its " +
                                        "own format, or with none where it has one plane.");
        }

        if (Description.Format.PlaneCount > 1)
        {
            CheckPlanesSupported();
        }
    }

    private void CheckPlanesSupported()
    {
        if (Description.Format.Value != PixelFormat.G8_B8R8_2PLANE_420_UNORM)
        {
            throw new NotSupportedException($"The Metal back end has textures of planes in NV12 alone, not {Description.Format}.");
        }

        if (Description.Width % 2 != 0 || Description.Height % 2 != 0)
        {
            throw new NotSupportedException($"{Description.Width}x{Description.Height} of NV12: its color is one to " +
                                            "2 by 2 pixels, so its sides are even.");
        }

        if (Description.Dimension != TextureDimension.Texture2D || Layers > 1 || Levels > 1 ||
            Description.Samples != MSAALevel.None)
        {
            throw new NotSupportedException("A texture of NV12 is of one layer, one level and one sample.");
        }
    }

    private void TakeImage(MetalTexture image)
    {
        Image = image;
        _id = image.GpuResourceID;
        _type = image.TextureType;
    }

    private void TakeChroma(MetalTexture chroma)
    {
        Chroma = chroma;
        ChromaId = chroma.GpuResourceID;
    }

    private void LetGoOfImage()
    {
        lock (_sync)
        {
            foreach (var (view, _) in _views.Values)
            {
                _main.Releases.Add(view);
            }

            _views.Clear();
        }

        LetGoOf(Image);
        LetGoOf(Chroma);
        Image = null;
        Chroma = null;
    }

    private void LetGoOf(MetalTexture image)
    {
        if (image == null)
        {
            return;
        }

        if (_ownsImage)
        {
            _main.Releases.AddListed(image);
        }
        else
        {
            _main.Releases.Add(image);
        }
    }
}
