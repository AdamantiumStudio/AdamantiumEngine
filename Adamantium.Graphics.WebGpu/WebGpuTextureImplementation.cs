using System;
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
    private uint _firstLevel;

    public WebGpuTextureImplementation(WebGpuMainGraphicsDevice main, ITexture texture) : this(main, texture, null)
    {
    }

    private WebGpuTextureImplementation(WebGpuMainGraphicsDevice main, ITexture texture, GpuTexture image)
    {
        _main = main;
        _texture = texture;
        _ownsImage = image == null;
        Image = image;
    }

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
            Format = Description.Format.WebGpuFormat(_main.Adapter),
            Usage = UsageOf(Description)
        });
        View = CreateView(Description.Dimension, 0, Levels);
    }

    public bool CanFillMipmaps(SurfaceFormat format) => format.IsDrawnAndFiltered(_main.Adapter);

    public void FillMipmaps()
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
                _main.Blit.Halve(Image, Description.Format, layer, level);
            }
        }
    }

    public void TransitionLayout(TextureLayout layout) => _texture.Layout = layout;

    public void ReleaseReadBackBuffer()
    {
    }

    public ITextureImplementation CreateView(ITexture view)
    {
        var made = new WebGpuTextureImplementation(_main, view, Image);
        made.View = made.CreateView(Description.Dimension, 0, Levels);
        return made;
    }

    public ITextureImplementation CreateLevelView(ITexture view, uint level)
    {
        var made = new WebGpuTextureImplementation(_main, view, Image) { _firstLevel = level };
        made.View = made.CreateView(view.Description.Dimension, level, 1);
        return made;
    }

    public void Dispose()
    {
        View?.Dispose();
        View = null;
        if (_ownsImage && Image != null)
        {
            Image.Destroy();
            Image.Dispose();
        }

        Image = null;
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
            !_main.Adapter.Has(GpuFeatureName.TextureCompressionUnaligned))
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
            Dimension = dimension switch
            {
                TextureDimension.Texture1D => GpuTextureViewDimension.Dimension1D,
                TextureDimension.Texture3D => GpuTextureViewDimension.Dimension3D,
                TextureDimension.TextureCube when Layers > 6 => GpuTextureViewDimension.CubeArray,
                TextureDimension.TextureCube => GpuTextureViewDimension.Cube,
                _ when Layers > 1 => GpuTextureViewDimension.Dimension2DArray,
                _ => GpuTextureViewDimension.Dimension2D
            },
            Aspect = isDepthAlone ? GpuTextureAspect.DepthOnly : GpuTextureAspect.All,
            BaseMipLevel = level,
            MipLevelCount = levels
        });
    }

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

        // Its smaller levels are made by drawing: WebGPU has no scaling copy.
        if (description.MipLevels > 1 && !IsVolume && CanFillMipmaps(description.Format))
        {
            usage |= GpuTextureUsage.RenderAttachment | GpuTextureUsage.TextureBinding;
        }

        return usage;
    }
}
