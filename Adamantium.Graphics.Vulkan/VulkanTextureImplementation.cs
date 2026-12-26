using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using HostImage = Adamantium.Imaging.Image;
using Image = Adamantium.Vulkan.Core.Image;
using VkBuffer = Adamantium.Vulkan.Core.Buffer;

namespace Adamantium.Graphics.Vulkan;

/// <summary>A texture's image in Vulkan: its memory and views, and the copies and barriers done to it.</summary>
internal sealed unsafe class VulkanTextureImplementation : ITextureImplementation
{
    private const ulong LoggedImageBytes = 16UL << 20;

    private readonly VulkanGraphicsDevice _device;
    private readonly ITexture _texture;
    private readonly bool _ownsImage;
    private readonly bool _ownsView;
    private readonly object _stagingLock = new();
    private DeviceMemory _memory;
    private VkBuffer _stagingBuffer;
    private DeviceMemory _stagingMemory;
    private ulong _stagingSize;
    private nuint _stagingData;
    private bool _readBackGone;
    private SamplerYcbcrConversion _conversion;
    private ImageViewCreateInfo[] _levelInfos;
    private ImageView[] _levelViews;
    private ulong _imageMemoryBytes;

    public VulkanTextureImplementation(VulkanGraphicsDevice device, ITexture texture)
        : this(device, texture, null, true, true)
    {
    }

    private VulkanTextureImplementation(VulkanGraphicsDevice device, ITexture texture, Image image, bool ownsImage,
        bool ownsView)
    {
        _device = device;
        _texture = texture;
        Image = image;
        _ownsImage = ownsImage;
        _ownsView = ownsView;
        if (image != null)
        {
            NameImage();
        }
    }

    public Image Image { get; private set; }

    public ImageView View { get; private set; }

    public ImageViewCreateInfo Info { get; private set; }

    public DeviceMemory Memory => _memory;

    public bool SharesImageOfAnotherTexture { get; private set; }

    public IntPtr NativePointer => Image == null ? IntPtr.Zero : (IntPtr)Image.NativePointer;

    public ulong DeviceMemoryBytes => _imageMemoryBytes;

    private VulkanGraphicsDevice Device => _device;

    private TextureDescription Description => _texture.Description;

    private TextureLayout RestingLayout => Description.DesiredImageLayout == TextureLayout.Undefined
        ? _texture.Layout
        : Description.DesiredImageLayout;

    /// <summary>The implementation of <paramref name="texture"/> made of <paramref name="image"/>, which another owns.</summary>
    public static VulkanTextureImplementation Borrow(VulkanGraphicsDevice device, ITexture texture, Image image,
        bool withView)
    {
        var made = new VulkanTextureImplementation(device, texture, image, false, withView);
        if (withView)
        {
            try
            {
                made.CreateView();
            }
            catch
            {
                made.Dispose();
                throw;
            }
        }

        return made;
    }

    /// <summary>The implementation of <paramref name="texture"/> whose memory the given chains export or import.</summary>
    public static VulkanTextureImplementation CreateExternal(VulkanGraphicsDevice device, ITexture texture,
        object imagePNext, Func<Image, object> allocPNextFactory, Action allocationRefused, uint memoryTypeBits)
    {
        var made = new VulkanTextureImplementation(device, texture);
        try
        {
            made.CreateImage(MemoryPropertyFlags.DeviceLocal, imagePNext, allocPNextFactory, allocationRefused,
                memoryTypeBits);
            made.CreateView();
        }
        catch
        {
            made.Dispose();
            throw;
        }

        return made;
    }

    public void Create()
    {
        if (Image != null)
        {
            throw new InvalidOperationException("The texture's image is made already.");
        }

        CreateImage(MemoryPropertyFlags.DeviceLocal);
        CreateView();
    }

    public bool CanFillMipmaps(SurfaceFormat format)
    {
        Device.Adapter.Adapter.GetPhysicalDeviceFormatProperties(format.VulkanFormat(), out var properties);
        const FormatFeatureFlagBits halving = FormatFeatureFlagBits.BlitSrcBit | FormatFeatureFlagBits.BlitDstBit
                                              | FormatFeatureFlagBits.SampledImageFilterLinearBit;
        return (properties.OptimalTilingFeatures & halving) == halving;
    }

    public void Upload(ulong size, Action<IntPtr> write, TextureDataRegion[] regions = null)
    {
        CreateBuffer(size, BufferUsageFlagBits.TransferSrcBit,
            MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent, out var stagingBuffer,
            out var stagingMemory);
        try
        {
            write((IntPtr)Device.MapMemory(stagingMemory, 0, size, 0));
            Device.UnmapMemory(stagingMemory);

            TransitionLayout(TextureLayout.CopyDestination);
            var copies = regions == null ? CopiesToFirstLevel() : CopiesOf(regions);
            var commandBuffer = Device.BeginSingleTimeCommand();
            commandBuffer.CopyBufferToImage(stagingBuffer, Image, ImageLayout.TransferDstOptimal, (uint)copies.Length,
                copies);
            Device.EndSingleTimeCommand(commandBuffer);
            TransitionLayout(Description.DesiredImageLayout);
        }
        finally
        {
            Device.Destroy(stagingBuffer);
            Device.Destroy(stagingMemory);
        }
    }

    public void FillMipmaps()
    {
        var commands = Device.BeginSingleTimeCommand();
        FillMipmaps(Device, commands, _texture, Description.MipLevels, Math.Max(1u, Description.ArrayLayers),
            new Blit());
        Device.EndSingleTimeCommand(commands);
    }

    /// <summary>Records each level below the first as a linear blit of the one above; read by shaders before and after.</summary>
    internal static void FillMipmaps(VulkanGraphicsDevice device, CommandBuffer commands, ITexture texture,
        uint levels, uint layers, Blit blit)
    {
        const PipelineStageFlagBits2 readers = VulkanGraphicsDevice.ShaderReaders;
        var image = texture.GetImage();
        device.InsertImageMemoryBarrier(commands, texture, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.TransferWriteBit,ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal,
            readers, PipelineStageFlagBits2.AllTransferBit, 1, levels - 1);
        device.InsertImageMemoryBarrier(commands, texture, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.TransferReadBit, ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferSrcOptimal,
            readers, PipelineStageFlagBits2.AllTransferBit, 0, 1);
        var width = (int)texture.Width;
        var height = (int)texture.Height;
        var depth = Math.Max(1, (int)texture.Depth);
        for (var level = 1u; level < levels; level++)
        {
            var halfWidth = Math.Max(1, width / 2);
            var halfHeight = Math.Max(1, height / 2);
            var halfDepth = Math.Max(1, depth / 2);
            blit.Record(commands, image, level - 1, new Rectangle<int>(0, 0, width, height), depth, image, level,
                new Rectangle<int>(0, 0, halfWidth, halfHeight), halfDepth, layers, Filter.Linear);
            device.InsertImageMemoryBarrier(commands, texture, AccessFlagBits2.TransferReadBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.TransferSrcOptimal, ImageLayout.ShaderReadOnlyOptimal,
                PipelineStageFlagBits2.AllTransferBit, readers, level - 1, 1);
            device.InsertImageMemoryBarrier(commands, texture, AccessFlagBits2.TransferWriteBit,
                AccessFlagBits2.TransferReadBit, ImageLayout.TransferDstOptimal, ImageLayout.TransferSrcOptimal,
                PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit, level, 1);
            width = halfWidth;
            height = halfHeight;
            depth = halfDepth;
        }

        device.InsertImageMemoryBarrier(commands, texture, AccessFlagBits2.TransferReadBit,
            AccessFlagBits2.ShaderReadBit, ImageLayout.TransferSrcOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.AllTransferBit, readers, levels - 1, 1);
    }

    public void CopyLayersTo(ITexture destination, uint layers, TextureLayout destinationLayout)
    {
        var levels = Math.Max(1u, Description.MipLevels);
        var into = destination.Description;
        if (layers > Math.Max(1u, Description.ArrayLayers) || layers > Math.Max(1u, into.ArrayLayers))
        {
            throw new ArgumentOutOfRangeException(nameof(layers), layers,
                "More layers than the source or the destination holds.");
        }

        if (into.Format != Description.Format || into.Width != Description.Width || into.Height != Description.Height ||
            Math.Max(1u, into.MipLevels) < levels)
        {
            throw new ArgumentException("The destination has another format or size, or fewer levels.",
                nameof(destination));
        }

        var target = destination.Implementation;
        if (levels == 1)
        {
            var restingLayout = _texture.Layout;
            TransitionLayout(TextureLayout.CopySource);
            target.TransitionLayout(TextureLayout.CopyDestination);

            var copyCommands = Device.BeginSingleTimeCommand();
            copyCommands.CopyImage(Image, ImageLayout.TransferSrcOptimal, destination.GetImage(),
                ImageLayout.TransferDstOptimal, 1, LayerCopy(layers, 0, _texture.Width, _texture.Height));
            Device.EndSingleTimeCommand(copyCommands);

            if (restingLayout is not (TextureLayout.Undefined or TextureLayout.Preinitialized))
            {
                TransitionLayout(restingLayout);
            }

            target.TransitionLayout(destinationLayout);
            return;
        }

        var sourceLayout = (ImageLayout)_texture.Layout;
        var commandBuffer = Device.BeginSingleTimeCommand();
        Device.InsertImageMemoryBarrier(commandBuffer, _texture, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.TransferReadBit, sourceLayout, ImageLayout.TransferSrcOptimal,
            PipelineStageFlagBits2.FragmentShaderBit, PipelineStageFlagBits2.AllTransferBit);
        Device.InsertImageMemoryBarrier(commandBuffer, destination, 0, AccessFlagBits2.TransferWriteBit,
            (ImageLayout)destination.Layout, ImageLayout.TransferDstOptimal, PipelineStageFlagBits2.TopOfPipeBit,
            PipelineStageFlagBits2.AllTransferBit);
        for (var level = 0u; level < levels; level++)
        {
            commandBuffer.CopyImage(Image, ImageLayout.TransferSrcOptimal, destination.GetImage(),
                ImageLayout.TransferDstOptimal, 1, LayerCopy(layers, level,
                    Math.Max(1u, _texture.Width >> (int)level), Math.Max(1u, _texture.Height >> (int)level)));
        }

        if (sourceLayout is not (ImageLayout.Undefined or ImageLayout.Preinitialized))
        {
            Device.InsertImageMemoryBarrier(commandBuffer, _texture, AccessFlagBits2.TransferReadBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.TransferSrcOptimal, sourceLayout,
                PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.FragmentShaderBit);
        }

        Device.InsertImageMemoryBarrier(commandBuffer, destination, AccessFlagBits2.TransferWriteBit,
            AccessFlagBits2.ShaderReadBit, ImageLayout.TransferDstOptimal, (ImageLayout)destinationLayout,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.FragmentShaderBit);
        Device.EndSingleTimeCommand(commandBuffer);
    }

    public void TransitionLayout(TextureLayout layout)
    {
        var commandBuffer = Device.BeginSingleTimeCommand();
        RecordLayoutTransition(commandBuffer, layout);
        Device.EndSingleTimeCommand(commandBuffer);
    }

    public void CopyTo(HostImage destination, uint layer, uint level)
    {
        if (Device.Adapter.SupportsHostImageCopy && Description.Usage.HasFlag(TextureUsage.HostTransfer))
        {
            CopyImageToHostMemory(destination, layer, level);
            return;
        }

        lock (_stagingLock)
        {
            ObjectDisposedException.ThrowIf(_readBackGone, _texture);
            CopyThroughStagingBuffer(destination, layer, level);
        }
    }

    public void ReleaseReadBackBuffer()
    {
        lock (_stagingLock)
        {
            ReleaseStagingBuffer();
        }
    }

    public ITextureImplementation CreateView(ITexture view)
    {
        var made = Borrow(_device, view, Image, true);
        made.SharesImageOfAnotherTexture = true;
        return made;
    }

    public ITextureImplementation CreateLevelView(ITexture view, uint level) =>
        new VulkanTextureImplementation(_device, view, Image, false, false)
        {
            View = GetLevelView(level),
            Info = GetLevelViewInfo(level),
            SharesImageOfAnotherTexture = true
        };

    /// <summary>A view of one mip level and every layer of it, made on first use and cached; a cube's is an array of faces.</summary>
    public ImageView GetLevelView(uint level)
    {
        var levels = Math.Max(1u, Description.MipLevels);
        if (level >= levels) level = levels - 1;

        _levelViews ??= new ImageView[levels];
        _levelInfos ??= new ImageViewCreateInfo[levels];
        if (_levelViews[level] != null) return _levelViews[level];

        var info = new ImageViewCreateInfo
        {
            Image = Image,
            ViewType = Info.ViewType is ImageViewType.Cube or ImageViewType.CubeArray ? ImageViewType._2dArray : Info.ViewType,
            Format = Info.Format,
            Components = Info.Components,
            PNext = Info.PNext,
            SubresourceRange = new ImageSubresourceRange
            {
                AspectMask = (ImageAspectFlagBits)Description.ImageAspect,
                BaseMipLevel = level,
                LevelCount = 1,
                BaseArrayLayer = 0,
                LayerCount = Description.ArrayLayers > 1 ? Description.ArrayLayers : 1
            }
        };

        _levelInfos[level] = info;
        _levelViews[level] = Device.LogicalDevice.CreateImageView(info);
        return _levelViews[level];
    }

    /// <summary>The create-info of <see cref="GetLevelView"/>'s view - what a descriptor write is handed.</summary>
    public ImageViewCreateInfo GetLevelViewInfo(uint level)
    {
        GetLevelView(level);
        return _levelInfos[Math.Min(level, (uint)_levelInfos.Length - 1)];
    }

    /// <summary>The copies of an NV12 rectangle whose pixels lie at <paramref name="offset"/>: each plane's to its own.</summary>
    internal static BufferImageCopy[] CopiesToPlanes(ulong offset, int x, int y, uint width, uint height) =>
    [
        CopyToPlane(ImageAspectFlagBits.Plane0Bit, offset, x, y, width, height),
        CopyToPlane(ImageAspectFlagBits.Plane1Bit, offset + (ulong)width * height, x / 2, y / 2, width / 2, height / 2)
    ];

    /// <summary>The descriptors a combined image sampler of <paramref name="conversion"/> takes in a row; at least one.</summary>
    internal static uint DescriptorCountOf(VulkanGraphicsDevice device, YCbCrConversion conversion)
    {
        var asked = new SamplerYcbcrConversionImageFormatProperties();
        var properties = new ImageFormatProperties2 { PNext = asked };
        var result = device.Adapter.Adapter.GetPhysicalDeviceImageFormatProperties2(new PhysicalDeviceImageFormatInfo2
        {
            Format = conversion.Format.VulkanFormat(),
            Type = ImageType._2d,
            Tiling = ImageTiling.Optimal,
            Usage = ImageUsageFlagBits.SampledBit
        }, ref properties);
        return result == Result.Success ? Math.Max(1u, asked.CombinedImageSamplerDescriptorCount) : 1u;
    }

    /// <summary>A Vulkan conversion of <paramref name="conversion"/>, made alike for a texture's view and its sampler.</summary>
    /// <exception cref="NotSupportedException">The device converts no texture, or none of that format.</exception>
    internal static SamplerYcbcrConversion CreateConversion(VulkanGraphicsDevice device, YCbCrConversion conversion)
    {
        var result = device.LogicalDevice.CreateSamplerYcbcrConversion(ConversionInfoOf(device, conversion, out _), null,
            out var made);
        if (result != Result.Success)
        {
            throw new GraphicsEngineException($"Could not make the Y'CbCr conversion {conversion}: {result}");
        }

        return made;
    }

    /// <summary>The sampler a shader reads a texture of <paramref name="conversion"/> with, through <paramref name="made"/>.</summary>
    internal static SamplerCreateInfo YCbCrSamplerInfoOf(VulkanGraphicsDevice device, YCbCrConversion conversion,
        SamplerYcbcrConversion made)
    {
        ConversionInfoOf(device, conversion, out var filter);
        return new SamplerCreateInfo
        {
            MagFilter = filter,
            MinFilter = filter,
            MipmapMode = SamplerMipmapMode.Nearest,
            AddressModeU = SamplerAddressMode.ClampToEdge,
            AddressModeV = SamplerAddressMode.ClampToEdge,
            AddressModeW = SamplerAddressMode.ClampToEdge,
            MaxLod = 0,
            BorderColor = BorderColor.FloatOpaqueBlack,
            PNext = new SamplerYcbcrConversionInfo { Conversion = made }
        };
    }

    private static SamplerYcbcrConversionCreateInfo ConversionInfoOf(VulkanGraphicsDevice device,
        YCbCrConversion conversion, out Filter filter)
    {
        var adapter = device.Adapter;
        if (!adapter.SupportsYCbCrConversion)
        {
            throw new NotSupportedException(
                $"{adapter.Name} turns no Y'CbCr texture to RGB as it samples it.");
        }

        adapter.Adapter.GetPhysicalDeviceFormatProperties(conversion.Format.VulkanFormat(), out var properties);
        var features = properties.OptimalTilingFeatures;
        var midpoint = (features & FormatFeatureFlagBits.MidpointChromaSamplesBit) != 0;
        var cosited = (features & FormatFeatureFlagBits.CositedChromaSamplesBit) != 0;
        if ((features & FormatFeatureFlagBits.SampledImageBit) == 0 || !midpoint && !cosited)
        {
            throw new NotSupportedException(
                $"{adapter.Name} samples no {conversion.Format.Value} texture as Y'CbCr.");
        }

        var linear = (features & FormatFeatureFlagBits.SampledImageYcbcrConversionLinearFilterBit) != 0
                     && (features & FormatFeatureFlagBits.SampledImageFilterLinearBit) != 0;
        filter = linear ? Filter.Linear : Filter.Nearest;
        return new SamplerYcbcrConversionCreateInfo
        {
            Format = conversion.Format.VulkanFormat(),
            YcbcrModel = conversion.Matrix switch
            {
                YCbCrMatrix.Bt601 => SamplerYcbcrModelConversion.Ycbcr601,
                YCbCrMatrix.Bt2020 => SamplerYcbcrModelConversion.Ycbcr2020,
                _ => SamplerYcbcrModelConversion.Ycbcr709
            },
            YcbcrRange = conversion.Range == YCbCrRange.Full ? SamplerYcbcrRange.Full : SamplerYcbcrRange.Narrow,
            Components = new ComponentMapping
            {
                R = ComponentSwizzle.Identity,
                G = ComponentSwizzle.Identity,
                B = ComponentSwizzle.Identity,
                A = ComponentSwizzle.Identity
            },
            XChromaOffset = cosited ? ChromaLocation.CositedEven : ChromaLocation.Midpoint,
            YChromaOffset = midpoint ? ChromaLocation.Midpoint : ChromaLocation.CositedEven,
            ChromaFilter = filter,
            ForceExplicitReconstruction = false
        };
    }

    private static BufferImageCopy CopyToPlane(ImageAspectFlagBits plane, ulong offset, int x, int y, uint width,
        uint height) => new()
    {
        BufferOffset = offset,
        BufferRowLength = width,
        BufferImageHeight = height,
        ImageSubresource = new ImageSubresourceLayers { AspectMask = plane, MipLevel = 0, BaseArrayLayer = 0, LayerCount = 1 },
        ImageOffset = new Offset3D { X = x, Y = y },
        ImageExtent = new Extent3D { Width = width, Height = height, Depth = 1 }
    };

    private static ImageCopy LayerCopy(uint layers, uint level, uint width, uint height)
    {
        return new ImageCopy
        {
            SrcSubresource = new ImageSubresourceLayers
            {
                AspectMask = ImageAspectFlagBits.ColorBit,
                MipLevel = level,
                BaseArrayLayer = 0,
                LayerCount = layers,
            },
            DstSubresource = new ImageSubresourceLayers
            {
                AspectMask = ImageAspectFlagBits.ColorBit,
                MipLevel = level,
                BaseArrayLayer = 0,
                LayerCount = layers,
            },
            SrcOffset = new Offset3D(),
            DstOffset = new Offset3D(),
            Extent = new Extent3D { Width = width, Height = height, Depth = 1 },
        };
    }

    private static BufferImageCopy[] CopiesOf(TextureDataRegion[] regions)
    {
        var copies = new BufferImageCopy[regions.Length];
        for (var i = 0; i < regions.Length; i++)
        {
            var region = regions[i];
            copies[i] = new BufferImageCopy
            {
                BufferOffset = region.Offset,
                ImageSubresource = new ImageSubresourceLayers
                {
                    AspectMask = ImageAspectFlagBits.ColorBit, MipLevel = region.Level,
                    BaseArrayLayer = region.Layer, LayerCount = 1
                },
                ImageExtent = new Extent3D { Width = region.Width, Height = region.Height, Depth = region.Depth }
            };
        }

        return copies;
    }

    private BufferImageCopy[] CopiesToFirstLevel()
    {
        var description = Description;
        if (((SurfaceFormat)description.Format).PlaneCount > 1)
        {
            return CopiesToPlanes(0, 0, 0, description.Width, description.Height);
        }

        return
        [
            new BufferImageCopy
            {
                ImageSubresource = new ImageSubresourceLayers
                {
                    AspectMask = ImageAspectFlagBits.ColorBit, MipLevel = 0, BaseArrayLayer = 0, LayerCount = 1
                },
                ImageExtent = new Extent3D
                {
                    Width = description.Width, Height = description.Height, Depth = description.Depth
                }
            }
        ];
    }

    private void NameImage()
    {
        if (Device.MainDevice.IsInDebugMode)
        {
            Device.SetObjectDebugName((ulong)Image.NativePointer, ObjectType.Image, _texture.Name);
        }
    }

    private ulong CheckLimits(TextureDescription description)
    {
        var limits = Device.Adapter.AdapterProperties.Limits;
        var cube = description.Dimension == TextureDimension.TextureCube;
        var imageType = description.VulkanImageType();
        var (side, kind) = imageType switch
        {
            ImageType._1d => (limits.MaxImageDimension1D, "1D"),
            ImageType._3d => (limits.MaxImageDimension3D, "3D"),
            _ when cube => (limits.MaxImageDimensionCube, "cube"),
            _ => (limits.MaxImageDimension2D, "2D")
        };
        var largest = Math.Max(description.Width, Math.Max(description.Height,
            imageType == ImageType._3d ? description.Depth : 1));
        if (largest > side)
        {
            throw new NotSupportedException(
                $"A {kind} texture of {description.Width}×{description.Height} is past this device's {side} a side.");
        }

        var (halvedAcross, halvedDown) = description.Format.VulkanFormat() switch
        {
            Format.G8_B8R8_2PLANE_420_UNORM or Format.G8_B8_R8_3PLANE_420_UNORM
                or Format.G10X6_B10X6R10X6_2PLANE_420_UNORM_3PACK16 or Format.G16_B16R16_2PLANE_420_UNORM => (true, true),
            Format.G8_B8R8_2PLANE_422_UNORM or Format.G8_B8_R8_3PLANE_422_UNORM => (true, false),
            _ => (false, false)
        };
        if (halvedAcross && description.Width % 2 != 0 || halvedDown && description.Height % 2 != 0)
        {
            throw new NotSupportedException(
                $"A {description.Format} texture of {description.Width}×{description.Height}: one of planes is of an " +
                "even width and height, its chroma of half as many pixels each way.");
        }

        if (cube && description.ArrayLayers > 6 && !Device.Adapter.SupportsImageCubeArray)
        {
            throw new NotSupportedException("This device makes no array of cubes.");
        }

        if (description.ArrayLayers > limits.MaxImageArrayLayers)
        {
            throw new NotSupportedException(
                $"A texture of {description.ArrayLayers} layers is past this device's {limits.MaxImageArrayLayers}.");
        }

        if (description.ImageTiling == TextureTiling.DrmFormatModifier)
        {
            return 0;
        }

        var result = Device.Adapter.Adapter.GetPhysicalDeviceImageFormatProperties(description.Format.VulkanFormat(),
            imageType, (ImageTiling)description.ImageTiling, (ImageUsageFlagBits)description.Usage,
            description.CreateFlags(), out var format);
        if (result == Result.ErrorFormatNotSupported)
        {
            throw new NotSupportedException(
                $"This device makes no {description.Format} texture of {description.ImageTiling} tiling for {description.Usage}.");
        }

        if (result != Result.Success)
        {
            return 0;
        }

        var extent = format.MaxExtent;
        if (description.Width > extent.Width || description.Height > extent.Height || description.Depth > extent.Depth)
        {
            throw new NotSupportedException(
                $"A {description.Format} texture of {description.Width}×{description.Height}×{description.Depth} is past " +
                $"this device's {extent.Width}×{extent.Height}×{extent.Depth} for it.");
        }

        if (description.ArrayLayers > format.MaxArrayLayers || description.MipLevels > format.MaxMipLevels)
        {
            throw new NotSupportedException(
                $"A {description.Format} texture of {description.ArrayLayers} layers and {description.MipLevels} levels " +
                $"is past this device's {format.MaxArrayLayers} and {format.MaxMipLevels} for it.");
        }

        return format.MaxResourceSize;
    }

    private void CreateImage(MemoryPropertyFlags memoryProperties, object imagePNext = null,
        Func<Image, object> allocPNextFactory = null, Action allocationRefused = null, uint memoryTypeBits = uint.MaxValue)
    {
        var description = Description;
        var maxResourceSize = CheckLimits(description);
        var device = Device.LogicalDevice;
        var imageInfo = description.ToImageCreateInfo();
        if (imagePNext != null)
        {
            imageInfo.PNext = imagePNext;
        }
        else if (Device.Adapter.IsAmd && description.MipLevels > 1 && description.Usage.HasFlag(TextureUsage.ColorTarget))
        {
            // Its driver compresses the small levels together, and drawing into one spoils another; a texture whose
            // views may be of another format is not compressed.
            imageInfo.Flags |= ImageCreateFlagBits.MutableFormatBit;
        }

        var result = device.CreateImage(imageInfo, null, out var image);
        if (result != Result.Success)
        {
            var message = $"failed to create image: {result}";
            throw result == Result.ErrorOutOfDeviceMemory
                ? new OutOfDeviceMemoryException(message)
                : new GraphicsEngineException(message);
        }

        Image = image;
        device.GetImageMemoryRequirements(image, out var memRequirements);
        var typeBits = memRequirements.MemoryTypeBits & memoryTypeBits;
        if (typeBits == 0)
        {
            throw new NotSupportedException("No memory type the image takes is one the imported handle allows.");
        }

        if (maxResourceSize != 0 && memRequirements.Size > maxResourceSize)
        {
            throw new NotSupportedException(
                $"A {description.Format} texture of {description.Width}×{description.Height}×{description.Depth} and " +
                $"{description.ArrayLayers} layers takes {(ulong)memRequirements.Size} bytes, past this device's " +
                $"{maxResourceSize} for one image.");
        }

        var maxAllocation = Device.Adapter.MaxMemoryAllocationSize;
        if (maxAllocation != 0 && memRequirements.Size > maxAllocation)
        {
            throw new NotSupportedException(
                $"A {description.Format} texture of {description.Width}×{description.Height}×{description.Depth} and " +
                $"{description.ArrayLayers} layers takes {(ulong)memRequirements.Size} bytes, past this device's " +
                $"{maxAllocation} for one allocation.");
        }

        var imported = memoryTypeBits != uint.MaxValue;
        if (!Device.Adapter.TryFindMemoryIndex(typeBits, memoryProperties, out var typeIndex) && imported)
        {
            typeIndex = (uint)System.Numerics.BitOperations.TrailingZeroCount(typeBits);
        }

        var allocInfo = new MemoryAllocateInfo
        {
            AllocationSize = memRequirements.Size,
            MemoryTypeIndex = typeIndex
        };
        if ((typeBits & (1u << (int)allocInfo.MemoryTypeIndex)) == 0)
        {
            throw new NotSupportedException(
                $"None of the memory types the image may take (0x{typeBits:X}) is {memoryProperties}.");
        }

        if (allocPNextFactory != null)
        {
            allocInfo.PNext = allocPNextFactory(image);
        }

        var allocResult = Device.MainDevice.AllocateMemory(allocInfo, out var memory);
        if (allocResult != Result.Success)
        {
            allocationRefused?.Invoke();
            var mb = memRequirements.Size / (1024.0 * 1024.0);
            Serilog.Log.Logger.Error("[MEM] texture '{Name}' {Width}x{Height}x{Layers} {Format}: {Size:F1} MB refused ({Result})",
                _texture.Name, description.Width, description.Height, description.ArrayLayers, description.Format, mb,
                allocResult);
            var message = $"failed to allocate image memory: {allocResult}. Requested {mb:F1} MB " +
                          $"(memoryTypeIndex {allocInfo.MemoryTypeIndex}, typeBits 0x{memRequirements.MemoryTypeBits:X}); " +
                          $"image {description.Width}x{description.Height} {description.Format} " +
                          $"samples={description.Samples} mips={description.MipLevels}.";
            throw allocResult == Result.ErrorOutOfDeviceMemory
                ? new OutOfDeviceMemoryException(message)
                : new GraphicsEngineException(message);
        }

        _memory = memory;
        device.BindImageMemory(image, memory, 0);
        _texture.Layout = description.InitialLayout;
        _imageMemoryBytes = memRequirements.Size;
        Device.MainDevice.CountImageBytes((long)_imageMemoryBytes);
        if (memRequirements.Size >= LoggedImageBytes)
        {
            Serilog.Log.Logger.Debug("[MEM] texture '{Name}' {Width}x{Height}x{Layers} {Format}: {Size:F1} MB",
                _texture.Name, description.Width, description.Height, description.ArrayLayers, description.Format,
                memRequirements.Size / (1024.0 * 1024.0));
        }

        NameImage();
    }

    private void CreateView()
    {
        var description = Description;
        var createInfo = new ImageViewCreateInfo();
        createInfo.Image = Image;
        createInfo.ViewType = description.Dimension switch
        {
            TextureDimension.Texture1D => description.ArrayLayers > 1 ? ImageViewType._1dArray : ImageViewType._1d,
            TextureDimension.Texture2D => description.ArrayLayers > 1 ? ImageViewType._2dArray : ImageViewType._2d,
            TextureDimension.TextureCube => description.ArrayLayers > 6 ? ImageViewType.CubeArray : ImageViewType.Cube,
            _ => ImageViewType._3d
        };
        createInfo.Format = description.Format.VulkanFormat();
        createInfo.Components = new ComponentMapping
        {
            R = ComponentSwizzle.Identity,
            G = ComponentSwizzle.Identity,
            B = ComponentSwizzle.Identity,
            A = ComponentSwizzle.Identity
        };
        createInfo.SubresourceRange = new ImageSubresourceRange
        {
            AspectMask = (ImageAspectFlagBits)description.ImageAspect,
            BaseMipLevel = 0,
            LevelCount = Math.Max(1u, description.MipLevels),
            BaseArrayLayer = 0,
            LayerCount = description.ArrayLayers > 1 ? description.ArrayLayers : 1
        };
        if (description.YCbCrConversion is { } conversion)
        {
            _conversion = CreateConversion(Device, conversion);
            createInfo.PNext = new SamplerYcbcrConversionInfo { Conversion = _conversion };
        }

        View = Device.LogicalDevice.CreateImageView(createInfo);
        Info = createInfo;
    }

    private void CreateBuffer(ulong size, BufferUsageFlagBits usage, MemoryPropertyFlags memoryProperties,
        out VkBuffer buffer, out DeviceMemory bufferMemory)
    {
        var bufferInfo = new BufferCreateInfo
        {
            Size = size,
            Usage = usage,
            SharingMode = SharingMode.Exclusive
        };

        buffer = Device.LogicalDevice.CreateBuffer(bufferInfo);

        var memoryRequirements = Device.LogicalDevice.GetBufferMemoryRequirements(buffer);
        var typeBits = memoryRequirements.MemoryTypeBits;
        const MemoryPropertyFlags seen = MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent;
        var adapter = Device.Adapter;
        if (!adapter.TryFindMemoryIndex(typeBits, memoryProperties, out var memoryIndex) &&
            (!memoryProperties.HasFlag(seen) || !adapter.TryFindMemoryIndex(typeBits, seen, out memoryIndex)))
        {
            Device.Destroy(buffer);
            throw new NotSupportedException(
                $"None of the memory types the buffer may take (0x{typeBits:X}) is {memoryProperties}.");
        }

        var allocInfo = new MemoryAllocateInfo
        {
            AllocationSize = memoryRequirements.Size,
            MemoryTypeIndex = memoryIndex
        };

        var allocated = Device.MainDevice.AllocateMemory(allocInfo, out bufferMemory);
        if (allocated != Result.Success)
        {
            Device.Destroy(buffer);
            var message = $"failed to allocate the texture's staging buffer memory: {allocated}";
            throw allocated == Result.ErrorOutOfDeviceMemory
                ? new OutOfDeviceMemoryException(message)
                : new GraphicsEngineException(message);
        }

        if (Device.LogicalDevice.BindBufferMemory(buffer, bufferMemory, 0) != Result.Success)
        {
            Device.Destroy(buffer);
            Device.Destroy(bufferMemory);
            throw new Exception("failed to bind buffer memory!");
        }
    }

    private void CopyImageToHostMemory(HostImage destination, uint layer, uint level)
    {
        var rests = RestingLayout;
        TransitionLayout(TextureLayout.General);

        var size = destination.Description;
        var region = new ImageToMemoryCopy
        {
            PHostPointer = (nuint)destination.DataPointer.ToPointer(),
            MemoryRowLength = 0,
            MemoryImageHeight = 0,
            ImageSubresource = new ImageSubresourceLayers
            {
                AspectMask = ImageAspectFlagBits.ColorBit,
                MipLevel = level,
                BaseArrayLayer = layer,
                LayerCount = 1
            },
            ImageOffset = new Offset3D { X = 0, Y = 0, Z = 0 },
            ImageExtent = new Extent3D { Width = size.Width, Height = size.Height, Depth = 1 }
        };

        var copy = new CopyImageToMemoryInfo
        {
            SrcImage = Image,
            SrcImageLayout = ImageLayout.General,
            RegionCount = 1,
            PRegions = new[] { region }
        };

        Device.LogicalDevice.CopyImageToMemory(copy);
        TransitionLayout(rests);
    }

    private void CopyThroughStagingBuffer(HostImage destination, uint layer, uint level)
    {
        var size = destination.TotalSizeInBytes;
        if (_stagingBuffer == null || _stagingSize < size)
        {
            ReleaseStagingBuffer();
            CreateBuffer(size, BufferUsageFlagBits.TransferSrcBit | BufferUsageFlagBits.TransferDstBit, GetStagingMemory(),
                out var buffer, out var memory);
            nuint data;
            try
            {
                data = Device.MapMemory(memory, 0, size, 0);
            }
            catch
            {
                Device.Destroy(buffer);
                Device.Destroy(memory);
                throw;
            }

            _stagingBuffer = buffer;
            _stagingMemory = memory;
            _stagingData = data;
            _stagingSize = size;
            Device.MainDevice.CountStagingBytes((long)size);
        }

        var commandBuffer = Device.BeginSingleTimeCommand();
        var rests = RestingLayout;
        RecordLayoutTransition(commandBuffer, TextureLayout.CopySource);
        commandBuffer.CopyImageToBuffer(Image, (ImageLayout)_texture.Layout, _stagingBuffer, 1, new BufferImageCopy
        {
            ImageSubresource = new ImageSubresourceLayers
            {
                AspectMask = ImageAspectFlagBits.ColorBit,
                MipLevel = level,
                BaseArrayLayer = layer,
                LayerCount = 1
            },
            ImageExtent = new Extent3D
            {
                Width = destination.Description.Width, Height = destination.Description.Height, Depth = 1
            }
        });
        commandBuffer.PipelineBarrier2(new DependencyInfo
        {
            MemoryBarrierCount = 1,
            PMemoryBarriers = new[]
            {
                new MemoryBarrier2
                {
                    SrcStageMask = PipelineStageFlagBits2.AllTransferBit,
                    SrcAccessMask = AccessFlagBits2.TransferWriteBit,
                    DstStageMask = PipelineStageFlagBits2.HostBit,
                    DstAccessMask = AccessFlagBits2.HostReadBit
                }
            }
        });
        RecordLayoutTransition(commandBuffer, rests);
        Device.EndSingleTimeCommand(commandBuffer);
        System.Buffer.MemoryCopy((void*)_stagingData, destination.DataPointer.ToPointer(), size, size);
    }

    private void ReleaseStagingBuffer()
    {
        if (_stagingBuffer == null)
        {
            return;
        }

        Device.MainDevice.CountStagingBytes(-(long)_stagingSize);
        Device.UnmapMemory(_stagingMemory);
        Device.Destroy(_stagingBuffer);
        Device.Destroy(_stagingMemory);
        _stagingBuffer = null;
        _stagingMemory = null;
        _stagingData = 0;
        _stagingSize = 0;
    }

    private MemoryPropertyFlags GetStagingMemory()
    {
        const MemoryPropertyFlags cached = MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent | MemoryPropertyFlags.HostCached;
        var types = Device.Adapter.Adapter.GetPhysicalDeviceMemoryProperties();
        for (var i = 0; i < types.MemoryTypeCount; i++)
        {
            if (((MemoryPropertyFlags)types.MemoryTypes.Span[i].PropertyFlags).HasFlag(cached))
            {
                return cached;
            }
        }

        return MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent;
    }

    private void RecordLayoutTransition(CommandBuffer commandBuffer, TextureLayout layout)
    {
        var oldLayout = (ImageLayout)_texture.Layout;
        var newLayout = (ImageLayout)layout;
        var imageMemoryBarrier = new ImageMemoryBarrier2
        {
            OldLayout = oldLayout,
            NewLayout = newLayout,
            SrcQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED,
            DstQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED,
            Image = Image,
            SubresourceRange = new ImageSubresourceRange
            {
                BaseMipLevel = 0,
                LevelCount = Constants.VK_REMAINING_MIP_LEVELS,
                BaseArrayLayer = 0,
                LayerCount = Constants.VK_REMAINING_ARRAY_LAYERS
            }
        };

        var format = _texture.SurfaceFormat;
        if (newLayout == ImageLayout.DepthStencilAttachmentOptimal || format.HasDepthFormat())
        {
            imageMemoryBarrier.SubresourceRange.AspectMask = ImageAspectFlagBits.DepthBit;
            if (format.HasStencilFormat())
            {
                imageMemoryBarrier.SubresourceRange.AspectMask |= ImageAspectFlagBits.StencilBit;
            }
        }
        else
        {
            imageMemoryBarrier.SubresourceRange.AspectMask = ImageAspectFlagBits.ColorBit;
        }

        PipelineStageFlagBits2 sourceStage;
        switch (oldLayout)
        {
            case ImageLayout.Undefined:
            case ImageLayout.Preinitialized:
                imageMemoryBarrier.SrcAccessMask = 0;
                sourceStage = PipelineStageFlagBits2.TopOfPipeBit;
                break;
            case ImageLayout.ColorAttachmentOptimal:
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.ColorAttachmentWriteBit;
                sourceStage = PipelineStageFlagBits2.ColorAttachmentOutputBit;
                break;
            case ImageLayout.DepthStencilAttachmentOptimal:
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.DepthStencilAttachmentWriteBit;
                sourceStage = PipelineStageFlagBits2.EarlyFragmentTestsBit;
                break;
            case ImageLayout.TransferSrcOptimal:
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.TransferReadBit;
                sourceStage = PipelineStageFlagBits2.AllTransferBit;
                break;
            case ImageLayout.TransferDstOptimal:
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.TransferWriteBit;
                sourceStage = PipelineStageFlagBits2.AllTransferBit;
                break;
            case ImageLayout.ShaderReadOnlyOptimal:
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.ShaderReadBit;
                sourceStage = PipelineStageFlagBits2.FragmentShaderBit;
                break;
            case ImageLayout.PresentSrcKhr:
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.None;
                sourceStage = PipelineStageFlagBits2.BottomOfPipeBit;
                break;
            case ImageLayout.General:
                imageMemoryBarrier.SrcAccessMask = AccessFlagBits2.HostReadBit;
                sourceStage = PipelineStageFlagBits2.HostBit;
                break;
            default:
                throw new ArgumentException($"Transferring from {_texture.Layout} image layout is not supported yet");
        }

        PipelineStageFlagBits2 destinationStage;
        switch (newLayout)
        {
            case ImageLayout.TransferDstOptimal:
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.TransferWriteBit;
                destinationStage = PipelineStageFlagBits2.AllTransferBit;
                break;
            case ImageLayout.TransferSrcOptimal:
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.TransferReadBit;
                destinationStage = PipelineStageFlagBits2.AllTransferBit;
                break;
            case ImageLayout.ColorAttachmentOptimal:
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.ColorAttachmentWriteBit;
                destinationStage = PipelineStageFlagBits2.ColorAttachmentOutputBit;
                break;
            case ImageLayout.DepthStencilAttachmentOptimal:
                imageMemoryBarrier.DstAccessMask |= AccessFlagBits2.DepthStencilAttachmentReadBit |
                                                    AccessFlagBits2.DepthStencilAttachmentWriteBit;
                destinationStage = PipelineStageFlagBits2.EarlyFragmentTestsBit;
                break;
            case ImageLayout.ShaderReadOnlyOptimal:
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.ShaderReadBit;
                destinationStage = PipelineStageFlagBits2.FragmentShaderBit;
                break;
            case ImageLayout.PresentSrcKhr:
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.None;
                destinationStage = PipelineStageFlagBits2.BottomOfPipeBit;
                break;
            case ImageLayout.General:
                imageMemoryBarrier.DstAccessMask = AccessFlagBits2.HostReadBit;
                destinationStage = PipelineStageFlagBits2.HostBit;
                break;
            default:
                throw new ArgumentException($"Transferring to {newLayout} is not handled yet");
        }

        imageMemoryBarrier.SrcStageMask = sourceStage;
        imageMemoryBarrier.DstStageMask = destinationStage;

        commandBuffer.PipelineBarrier2(new DependencyInfo
        {
            PImageMemoryBarriers = new[] { imageMemoryBarrier },
            ImageMemoryBarrierCount = 1
        });

        _texture.Layout = layout;
    }

    public void Dispose()
    {
        if (_levelViews != null)
        {
            foreach (var levelView in _levelViews)
            {
                Device.Destroy(levelView);
            }

            _levelViews = null;
            _levelInfos = null;
        }

        lock (_stagingLock)
        {
            _readBackGone = true;
            ReleaseStagingBuffer();
            if (_ownsView)
            {
                Device.Destroy(View);
            }

            if (_ownsImage)
            {
                Device.Destroy(Image);
            }

            if (_conversion != null)
            {
                Device.LogicalDevice.DestroySamplerYcbcrConversion(_conversion);
                _conversion = null;
            }
        }

        if (_memory != null && _imageMemoryBytes > 0)
        {
            Device.MainDevice.CountImageBytes(-(long)_imageMemoryBytes);
            _imageMemoryBytes = 0;
        }

        Device.Destroy(_memory);
    }
}
