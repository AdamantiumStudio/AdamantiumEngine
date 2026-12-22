using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>A texture's image on WebGPU: the image, its view, the copies into it and out of it.</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class WebGpuTextureImplementation : ITextureImplementation
{
    private readonly WebGpuMainGraphicsDevice _main;
    private readonly ITexture _texture;
    private readonly bool _ownsImage;
    private readonly bool _isFiltered;
    private uint _firstLevel;
    private Dictionary<GpuTextureViewDimension, GpuTextureView> _otherViews;
    private Dictionary<uint, GpuTextureView> _levels;

    public WebGpuTextureImplementation(WebGpuMainGraphicsDevice main, ITexture texture) : this(main, texture, true)
    {
    }

    private WebGpuTextureImplementation(WebGpuMainGraphicsDevice main, ITexture texture, bool ownsImage)
    {
        _main = main;
        _texture = texture;
        _ownsImage = ownsImage;
        _isFiltered = texture.SurfaceFormat.IsFiltered(main.GraphicsAdapter);
    }

    /// <summary>A texture of a canvas, whose image is another each frame (<see cref="ReplaceImage"/>).</summary>
    public static WebGpuTextureImplementation OfCanvas(WebGpuMainGraphicsDevice main, ITexture texture) =>
        new(main, texture, false);

    public GpuTexture Image { get; private set; }

    public GpuTextureView View { get; private set; }

    public bool SharesImageOfAnotherTexture => !_ownsImage;

    public IntPtr NativePointer => IntPtr.Zero;

    public ulong DeviceMemoryBytes => _ownsImage && Image != null
        ? _texture.TotalSizeInBytes * (ulong)Description.Samples
        : 0;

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
        Image = _main.Device.CreateTexture(new GpuTextureDescriptor
        {
            Label = _texture.Name ?? "",
            Size = new GpuExtent3D(Description.Width, Math.Max(1u, Description.Height),
                IsVolume ? Math.Max(1u, Description.Depth) : Layers),
            MipLevelCount = Levels,
            SampleCount = (uint)Description.Samples,
            Dimension = Description.Dimension switch
            {
                TextureDimension.Texture1D => GpuTextureDimension.Dimension1D,
                TextureDimension.Texture3D => GpuTextureDimension.Dimension3D,
                _ => GpuTextureDimension.Dimension2D
            },
            Format = Description.Format.WebGpuFormat(_main.GraphicsAdapter),
            Usage = UsageOf(Description)
        });
        View = CreateView(Description.Dimension, 0, Levels);
    }

    public bool CanFillMipmaps(SurfaceFormat format) => format.IsDrawnAndFiltered(_main.GraphicsAdapter);

    public void FillMipmaps()
    {
        var encoder = _main.Device.CreateCommandEncoder();
        FillMipmaps(encoder);
        _main.Device.Queue.Submit(encoder.Finish());
    }

    /// <summary>Makes each level below the first from the one above, as <paramref name="encoder"/> records.</summary>
    public void FillMipmaps(GpuCommandEncoder encoder)
    {
        if (IsVolume || !CanFillMipmaps(Description.Format))
        {
            throw new NotSupportedException(
                $"WebGPU makes no smaller levels of a {Description.Dimension} of {Description.Format}.");
        }

        for (var layer = 0u; layer < Layers; layer++)
        {
            for (var level = 1u; level < Levels; level++)
            {
                _main.Blit.Halve(encoder, Image, Description.Format, layer, level);
            }
        }
    }

    /// <summary>The view a shader that declares <paramref name="dimension"/> reads the texture through.</summary>
    public GpuTextureView ViewOf(GpuTextureViewDimension dimension, GpuTextureSampleType type)
    {
        // Told here: WebGPU would say so later, and throw the whole frame away.
        if (type == GpuTextureSampleType.Float && !_isFiltered)
        {
            throw new NotSupportedException(
                $"WebGPU does not filter {Description.Format}, which {_texture.Name} is read as a color in.");
        }

        if (dimension == DimensionOf(_texture.Description.Dimension))
        {
            return View;
        }

        if (_otherViews == null || !_otherViews.TryGetValue(dimension, out var view))
        {
            view = Image.CreateView(new GpuTextureViewDescriptor
            {
                Dimension = dimension, BaseMipLevel = _firstLevel, MipLevelCount = Levels,
                ArrayLayerCount = dimension == GpuTextureViewDimension.Dimension2D ? 1 : null
            });
            (_otherViews ??= []).Add(dimension, view);
        }

        return view;
    }

    /// <summary>The view of one level alone, which is drawn into or copied from.</summary>
    public GpuTextureView LevelOf(uint level)
    {
        if (_levels == null || !_levels.TryGetValue(level, out var view))
        {
            view = Image.CreateView(new GpuTextureViewDescriptor
            {
                Dimension = GpuTextureViewDimension.Dimension2D, BaseMipLevel = _firstLevel + level, MipLevelCount = 1,
                ArrayLayerCount = 1
            });
            (_levels ??= []).Add(level, view);
        }

        return view;
    }

    public void TransitionLayout(TextureLayout layout) => _texture.Layout = layout;

    public void ReleaseReadBackBuffer()
    {
    }

    public ITextureImplementation CreateView(ITexture view)
    {
        var made = new WebGpuTextureImplementation(_main, view, false) { Image = Image };
        made.View = made.CreateView(Description.Dimension, 0, Levels);
        return made;
    }

    public ITextureImplementation CreateLevelView(ITexture view, uint level)
    {
        var made = new WebGpuTextureImplementation(_main, view, false) { Image = Image, _firstLevel = level };
        made.View = made.CreateView(view.Description.Dimension, level, 1);
        return made;
    }

    /// <summary>Takes the image the canvas gave for this frame, which its presenter disposes of.</summary>
    public void ReplaceImage(GpuTexture image)
    {
        DisposeViews();
        Image = image;
        View = CreateView(Description.Dimension, 0, Levels);
    }

    public void Dispose()
    {
        DisposeViews();
        DisposeParts();
        if (_ownsImage && Image != null)
        {
            Image.Destroy();
            Image.Dispose();
        }

        Image = null;
    }

    private void DisposeViews()
    {
        View?.Dispose();
        View = null;
        foreach (var view in _otherViews?.Values.ToArray() ?? [])
        {
            view.Dispose();
        }

        foreach (var view in _levels?.Values.ToArray() ?? [])
        {
            view.Dispose();
        }

        _otherViews = null;
        _levels = null;
    }

    private void CheckSupported()
    {
        // WebGPU tells of a wrong texture later and to the page alone, so what it refuses is refused here.
        if (Description.Samples is not (MSAALevel.None or MSAALevel.X4))
        {
            throw new NotSupportedException($"WebGPU draws with 1 or 4 samples a pixel, not {Description.Samples}.");
        }

        if (Description.Dimension == TextureDimension.Texture1D && (Layers > 1 || Levels > 1))
        {
            throw new NotSupportedException(
                $"A 1D texture has one layer and one level on WebGPU, not {Layers} and {Levels}.");
        }

        var (width, height) = CopySizeOf(Description.Width, Description.Height);
        if ((width != Description.Width || height != Math.Max(1u, Description.Height)) &&
            !_main.GraphicsAdapter.Has(GpuFeatureName.TextureCompressionUnaligned))
        {
            throw new NotSupportedException($"A texture of {Description.Format} is whole blocks on this browser: " +
                                            $"{width}x{height}, not {Description.Width}x{Description.Height}.");
        }
    }

    private GpuTextureView CreateView(TextureDimension dimension, uint level, uint levels)
    {
        var isDepthAlone = Description.ImageAspect == TextureAspects.Depth && Description.Format.HasStencilFormat();
        return Image.CreateView(new GpuTextureViewDescriptor
        {
            Dimension = DimensionOf(dimension),
            Aspect = isDepthAlone ? GpuTextureAspect.DepthOnly : GpuTextureAspect.All,
            BaseMipLevel = level,
            MipLevelCount = levels
        });
    }

    private GpuTextureViewDimension DimensionOf(TextureDimension dimension) => dimension switch
    {
        TextureDimension.Texture1D => GpuTextureViewDimension.Dimension1D,
        TextureDimension.Texture3D => GpuTextureViewDimension.Dimension3D,
        TextureDimension.TextureCube when Layers > 6 => GpuTextureViewDimension.CubeArray,
        TextureDimension.TextureCube => GpuTextureViewDimension.Cube,
        _ when Layers > 1 => GpuTextureViewDimension.Dimension2DArray,
        _ => GpuTextureViewDimension.Dimension2D
    };

    private GpuTextureUsage UsageOf(TextureDescription description)
    {
        // Any texture may be read back.
        var usage = GpuTextureUsage.CopySrc;
        var asked = description.Usage;
        if (asked.HasFlag(TextureUsage.CopyDestination)) usage |= GpuTextureUsage.CopyDst;
        if (asked.HasFlag(TextureUsage.Storage)) usage |= GpuTextureUsage.StorageBinding;
        if ((asked & (TextureUsage.Sampled | TextureUsage.InputAttachment)) != 0)
        {
            usage |= GpuTextureUsage.TextureBinding;
        }

        if ((asked & (TextureUsage.ColorTarget | TextureUsage.DepthStencilTarget)) != 0)
        {
            usage |= GpuTextureUsage.RenderAttachment;
        }

        // Its smaller levels, and copies that scale, are made by drawing: WebGPU has no scaling copy.
        var isDrawn = description.MipLevels > 1 ||
                      (asked & (TextureUsage.CopySource | TextureUsage.CopyDestination)) != 0;
        if (isDrawn && description.Dimension is TextureDimension.Texture2D or TextureDimension.TextureCube &&
            CanFillMipmaps(description.Format))
        {
            usage |= GpuTextureUsage.RenderAttachment | GpuTextureUsage.TextureBinding;
        }

        return usage;
    }
}
