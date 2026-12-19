using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using VulkanImage = Adamantium.Vulkan.Core.Image;
using Image = Adamantium.Imaging.Image;
using Color = Adamantium.Mathematics.Color;
using VkBuffer = Adamantium.Vulkan.Core.Buffer;

namespace Adamantium.Graphics;

public unsafe class Texture : GraphicsResource, ITexture
{
    // Each 16-bit sRGB value's linear one, worked out once: a format of 16 bits a channel has no sRGB form to decode it.
    private static readonly Lazy<ushort[]> LinearOfSrgb16 = new(MakeLinearOfSrgb16);

    private VulkanImage vulkanImage;
    private DeviceMemory vulkanImageMemory;
    private readonly object _stagingLock = new();
    private VkBuffer _stagingBuffer;
    private DeviceMemory _stagingMemory;
    private ulong _stagingSize;
    private nuint _stagingData;
    private bool _readBackGone;
    // Its view's own Vulkan conversion, of a texture of Y'CbCr: made as the shaders that read it make theirs, so the two
    // are alike.
    private SamplerYcbcrConversion _conversion;

    public TextureDescription Description;

    public uint Width => Description.Width;

    public uint Height => Description.Height;
    public uint Depth => Description.Depth;

    public SurfaceFormat SurfaceFormat => Description.Format;
    public ImageLayout ImageLayout { get; set; }
    public ulong TotalSizeInBytes { get; private set; }

    public IntPtr ManagedPointer => new IntPtr(NativePointer);

    public void* NativePointer => VulkanImage.NativePointer;
    public MSAALevel MSAALevel => Description.Samples;
    public ImageAspectFlagBits ImageAspect => Description.ImageAspect;

    private bool _disposeImage = true;

    protected VulkanImage VulkanImage => vulkanImage;
    protected DeviceMemory ImageMemory => vulkanImageMemory;
    protected ImageView ImageView { get; set; }

    protected Texture(IGraphicsDevice device, TextureDescription description, string name = "") : base(device, name)
    {
        Description = description;
        ImageLayout = description.InitialLayout;
        Build(() =>
        {
            Initialize();
            // One whose whole content is written first takes its layout from that.
            if (description.DesiredImageLayout != description.InitialLayout)
            {
                this.TransitionImageLayout(description.DesiredImageLayout);
            }
        });
    }

    /// <summary>Creates a texture whose image and memory take part in a cross-API shared-surface chain. The
    /// <paramref name="imagePNext"/> (external-memory image create info) and the <paramref name="allocPNextFactory"/>
    /// (export/import + dedicated allocation, given the created image) make the backing memory exportable or
    /// imported. The caller (see <see cref="SharedSurface"/>) owns layout transitions and handle export.
    /// <paramref name="allocationRefused"/> runs when the device refuses the allocation, so what the factory handed
    /// over - and the device did not take - is the caller's to free. The memory is of one of
    /// <paramref name="memoryTypeBits"/>: the types an imported handle allows.</summary>
    protected Texture(IGraphicsDevice device, TextureDescription description, object imagePNext,
        Func<VulkanImage, object> allocPNextFactory, string name = "", Action allocationRefused = null,
        uint memoryTypeBits = uint.MaxValue) : base(device, name)
    {
        Description = description;
        ImageLayout = description.InitialLayout;
        Build(() =>
        {
            CreateImage(Description, MemoryPropertyFlags.DeviceLocal, out vulkanImage, out vulkanImageMemory, imagePNext,
                allocPNextFactory, allocationRefused, memoryTypeBits);
            CreateImageView(Description);
        });
        if (GraphicsDevice.MainDevice.IsInDebugMode)
        {
            GraphicsDevice.SetObjectDebugName((ulong)VulkanImage.NativePointer, ObjectType.Image, Name);
        }
    }

    protected Texture(IGraphicsDevice device,
        VulkanImage vulkanImage, 
        TextureDescription description,
        ImageUsageFlagBits usage,
        string name = "") : 
        base(device, name)
    {
        Description = description;
        Description.Usage |= ImageUsageFlagBits.TransferDstBit | usage;
        ImageLayout = description.DesiredImageLayout;
        TotalSizeInBytes = CalculateTextureSize(Width, Height, Depth, Description.MipLevels,
            (uint)description.Format.SizeOfInBytes());
        this.vulkanImage = vulkanImage;
        _disposeImage = false;
        if (GraphicsDevice.MainDevice.IsInDebugMode)
        {
            GraphicsDevice.SetObjectDebugName((ulong)VulkanImage.NativePointer, ObjectType.Image, Name);
        }
    }

    protected Texture(IGraphicsDevice device, Image img, ImageUsageFlagBits usage, ImageLayout desiredLayout) :
        base(device)
    {
        Description = img.Description;
        Description.Usage |= ImageUsageFlagBits.TransferDstBit | usage;
        Description.DesiredImageLayout = desiredLayout;

        CopyDataToImage(img.TotalSizeInBytes, img.DataPointer, Regions(img));
    }

    // A flat picture of one layer, read in its final layout, whose format the device can halve with a linear blit.
    private bool CanFillMipmaps(TextureDescription picture)
    {
        if (picture.Dimension != TextureDimension.Texture2D || picture.ArrayLayers != 1
            || picture.Depth != 1 || Description.DesiredImageLayout != ImageLayout.ShaderReadOnlyOptimal)
        {
            return false;
        }

        GraphicsDevice.Adapter.Adapter.GetPhysicalDeviceFormatProperties(picture.Format, out var properties);
        const FormatFeatureFlagBits halving = FormatFeatureFlagBits.BlitSrcBit | FormatFeatureFlagBits.BlitDstBit
                                              | FormatFeatureFlagBits.SampledImageFilterLinearBit;
        return (properties.OptimalTilingFeatures & halving) == halving;
    }

    private void FillMipmaps()
    {
        var commands = GraphicsDevice.BeginSingleTimeCommand();
        FillMipmaps(commands);
        GraphicsDevice.EndSingleTimeCommand(commands);
    }

    /// <summary>Records each level below the first as a linear blit of the one above, half its size - every texel the
    /// average of the four it covers - so a surface seen small or at a slant reads the level its pixels span instead of
    /// shimmering. Every layer at once; the texture is read by shaders before and after. Outside rendering.</summary>
    public void FillMipmaps(CommandBuffer commands) =>
        FillMipmaps(GraphicsDevice, commands, this, Description.MipLevels, Math.Max(1u, Description.ArrayLayers));

    /// <summary>The same for any texture of <paramref name="device"/>, of <paramref name="levels"/> levels and
    /// <paramref name="layers"/> layers.</summary>
    internal static void FillMipmaps(IGraphicsDevice device, CommandBuffer commands, ITexture texture, uint levels,
        uint layers)
    {
        const PipelineStageFlagBits2 readers = PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ComputeShaderBit;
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
            var blit = new ImageBlit
            {
                SrcSubresource = new ImageSubresourceLayers
                    { AspectMask = ImageAspectFlagBits.ColorBit, MipLevel = level - 1, BaseArrayLayer = 0, LayerCount = layers },
                SrcOffsets = new[] { new Offset3D(), new Offset3D { X = width, Y = height, Z = depth } },
                DstSubresource = new ImageSubresourceLayers
                    { AspectMask = ImageAspectFlagBits.ColorBit, MipLevel = level, BaseArrayLayer = 0, LayerCount = layers },
                DstOffsets = new[] { new Offset3D(), new Offset3D { X = halfWidth, Y = halfHeight, Z = halfDepth } }
            };
            commands.BlitImage(image, ImageLayout.TransferSrcOptimal, image, ImageLayout.TransferDstOptimal, 1,
                blit, Filter.Linear);
            // The level above is done; the one just made is read for the next.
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

    private static BufferImageCopy[] Regions(Image image)
    {
        var description = image.Description;
        var volume = description.Dimension == TextureDimension.Texture3D;
        var layers = volume ? 1 : (int)description.ArraySize;
        var regions = new BufferImageCopy[layers * description.MipLevels];
        for (var layer = 0; layer < layers; layer++)
        {
            for (var level = 0; level < description.MipLevels; level++)
            {
                var buffer = image.GetPixelBuffer(layer, 0, level);
                regions[layer * description.MipLevels + level] = new BufferImageCopy
                {
                    BufferOffset = (ulong)(buffer.DataPointer - image.DataPointer),
                    ImageSubresource = new ImageSubresourceLayers
                    {
                        AspectMask = ImageAspectFlagBits.ColorBit, MipLevel = (uint)level,
                        BaseArrayLayer = (uint)layer, LayerCount = 1
                    },
                    ImageExtent = new Extent3D
                    {
                        Width = buffer.Width, Height = buffer.Height,
                        Depth = volume ? Math.Max(1, description.Depth >> level) : 1
                    }
                };
            }
        }

        return regions;
    }

    protected Texture(IGraphicsDevice device, IRawBitmap bitmap, ImageUsageFlagBits usage, ImageLayout desiredLayout,
        bool withMipmaps = false, bool srgb = false) : base(device)
    {
        Description = bitmap.GetImageDescription();
        if (srgb)
        {
            Description.Format = SrgbOf(Description.Format);
        }

        Description.Usage |= ImageUsageFlagBits.TransferDstBit | usage;
        Description.DesiredImageLayout = desiredLayout;

        if (Description.ArrayLayers > 1 || Description.MipLevels > 1 || Description.Depth > 1)
        {
            using var image = Image.From(bitmap);
            if (srgb && Description.Format == Format.R16G16B16A16_UNORM)
            {
                DecodeSrgb16(new Span<byte>((void*)image.DataPointer, checked((int)image.TotalSizeInBytes)));
            }

            CopyDataToImage(image.TotalSizeInBytes, image.DataPointer, Regions(image));
            return;
        }

        var fillsMipmaps = withMipmaps && CanFillMipmaps(Description);
        if (fillsMipmaps)
        {
            Description.MipLevels = (uint)CountMipLevels((int)Description.Width, (int)Description.Height, 1);
            Description.Usage |= ImageUsageFlagBits.TransferSrcBit;
        }

        // Only the picture's own level is copied; the smaller ones are made from it.
        var pixels = bitmap.GetRawPixels(0);
        if (srgb && Description.Format == Format.R16G16B16A16_UNORM)
        {
            pixels = LinearOfSrgb16Pixels(pixels);
        }

        CopyDataToImage((ulong)pixels.Length, pixels);
        if (fillsMipmaps && Description.MipLevels > 1)
        {
            Build(FillMipmaps);
        }
    }

    protected Texture(IGraphicsDevice device, ImageDescription description, byte[] data, ImageUsageFlagBits usage,
        ImageLayout desiredLayout, YCbCrConversion conversion = null) :
        base(device)
    {
        Description = description;
        Description.Usage |= ImageUsageFlagBits.TransferDstBit | usage;
        Description.DesiredImageLayout = desiredLayout;
        Description.YCbCrConversion = conversion;

        // Levels below the first the data does not hold: made from it, as a picture's are.
        var fillsMipmaps = Description.MipLevels > 1 && CanFillMipmaps(Description);
        if (fillsMipmaps)
        {
            Description.Usage |= ImageUsageFlagBits.TransferSrcBit;
        }

        CopyDataToImage((ulong)data.Length, data);
        if (fillsMipmaps)
        {
            Build(FillMipmaps);
        }
    }

    /// <summary>One texture whose layers are <paramref name="layers"/>, all uploaded in one copy.</summary>
    protected Texture(IGraphicsDevice device, ImageDescription description, IReadOnlyList<byte[]> layers, ImageUsageFlagBits usage, ImageLayout desiredLayout) :
        base(device)
    {
        Description = description;
        Description.Usage |= ImageUsageFlagBits.TransferDstBit | usage;
        Description.DesiredImageLayout = desiredLayout;

        var layerSize = (ulong)layers[0].Length;
        var totalSizeInBytes = layerSize * (ulong)layers.Count;

        Build(() =>
        {
            RefusePlanes("made of layers");
            CreateImage(Description, MemoryPropertyFlags.DeviceLocal, out vulkanImage, out vulkanImageMemory);
            Upload(totalSizeInBytes, mapped =>
            {
                for (var i = 0; i < layers.Count; i++)
                {
                    fixed (byte* layer = layers[i])
                    {
                        System.Buffer.MemoryCopy(layer, (byte*)mapped + layerSize * (ulong)i, layerSize, layerSize);
                    }
                }
            }, stagingBuffer => CopyBufferToLayers(stagingBuffer, vulkanImage, Description, layerSize, layers.Count));
            CreateImageView(Description);
        });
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

    private void CopyDataToImage(ulong totalSizeInBytes, IntPtr pointerToPixelData, BufferImageCopy[] regions = null)
    {
        Build(() =>
        {
            if (regions != null)
            {
                RefusePlanes("made of a picture's regions");
            }

            CheckPlanes(Description, totalSizeInBytes);
            CreateImage(Description, MemoryPropertyFlags.DeviceLocal, out vulkanImage, out vulkanImageMemory);
            Upload(totalSizeInBytes,
                mapped => System.Buffer.MemoryCopy(pointerToPixelData.ToPointer(), (void*)mapped, totalSizeInBytes,
                    totalSizeInBytes),
                stagingBuffer =>
                {
                    if (regions == null)
                    {
                        CopyBufferToImage(stagingBuffer, vulkanImage, Description);
                        return;
                    }

                    var commandBuffer = GraphicsDevice.BeginSingleTimeCommand();
                    commandBuffer.CopyBufferToImage(stagingBuffer, vulkanImage, ImageLayout.TransferDstOptimal,
                        (uint)regions.Length, regions);
                    GraphicsDevice.EndSingleTimeCommand(commandBuffer);
                });
            CreateImageView(Description);
        });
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

    private void Upload(ulong size, Action<nuint> fill, Action<VkBuffer> copy)
    {
        CreateBuffer(size,
            BufferUsageFlagBits.TransferSrcBit,
            MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent,
            out var stagingBuffer,
            out var stagingBufferMemory);
        try
        {
            fill(GraphicsDevice.MapMemory(stagingBufferMemory, 0, size, 0));
            GraphicsDevice.UnmapMemory(stagingBufferMemory);

            this.TransitionImageLayout(ImageLayout.TransferDstOptimal);
            copy(stagingBuffer);
            this.TransitionImageLayout(Description.DesiredImageLayout);
        }
        finally
        {
            GraphicsDevice.Destroy(stagingBuffer);
            GraphicsDevice.Destroy(stagingBufferMemory);
        }
    }

    private void CreateBuffer(ulong size, BufferUsageFlagBits usage, MemoryPropertyFlags memoryProperties, out VkBuffer buffer, out DeviceMemory bufferMemory)
    {
        var device = GraphicsDevice.LogicalDevice;

        var bufferInfo = new BufferCreateInfo();
        bufferInfo.Size = size;
        bufferInfo.Usage = usage;
        bufferInfo.SharingMode = SharingMode.Exclusive;

        buffer = GraphicsDevice.LogicalDevice.CreateBuffer(bufferInfo);

        var memoryRequirements = GraphicsDevice.LogicalDevice.GetBufferMemoryRequirements(buffer);
        var typeBits = memoryRequirements.MemoryTypeBits;
        // Cached memory where the buffer may take it, else any the host sees; never a type it cannot map.
        const MemoryPropertyFlags seen = MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent;
        var adapter = GraphicsDevice.Adapter;
        if (!adapter.TryFindMemoryIndex(typeBits, memoryProperties, out var memoryIndex) &&
            (!memoryProperties.HasFlag(seen) || !adapter.TryFindMemoryIndex(typeBits, seen, out memoryIndex)))
        {
            GraphicsDevice.Destroy(buffer);
            throw new NotSupportedException(
                $"None of the memory types the buffer may take (0x{typeBits:X}) is {memoryProperties}.");
        }

        var allocInfo = new MemoryAllocateInfo
        {
            AllocationSize = memoryRequirements.Size,
            MemoryTypeIndex = memoryIndex
        };

        var allocated = GraphicsDevice.MainDevice.AllocateMemory(allocInfo, out bufferMemory);
        if (allocated != Result.Success)
        {
            GraphicsDevice.Destroy(buffer);
            var message = $"failed to allocate the texture's staging buffer memory: {allocated}";
            throw allocated == Result.ErrorOutOfDeviceMemory
                ? new OutOfDeviceMemoryException(message)
                : new GraphicsEngineException(message);
        }

        if (GraphicsDevice.LogicalDevice.BindBufferMemory(buffer, bufferMemory, 0) != Result.Success)
        {
            GraphicsDevice.Destroy(buffer);
            GraphicsDevice.Destroy(bufferMemory);
            throw new Exception("failed to bind buffer memory!");
        }
    }

    private void CopyBufferToImage(VkBuffer buffer, VulkanImage image, TextureDescription description)
    {
        var commandBuffer = GraphicsDevice.BeginSingleTimeCommand();
        if (((SurfaceFormat)description.Format).PlaneCount > 1)
        {
            commandBuffer.CopyBufferToImage(buffer, image, ImageLayout.TransferDstOptimal, 2,
                CopiesToPlanes(0, 0, 0, description.Width, description.Height));
            GraphicsDevice.EndSingleTimeCommand(commandBuffer);
            return;
        }

        var region = new BufferImageCopy();
        region.BufferOffset = 0;
        region.BufferRowLength = 0;
        region.BufferImageHeight = 0;
        region.ImageSubresource = new ImageSubresourceLayers();
        region.ImageSubresource.AspectMask = ImageAspectFlagBits.ColorBit;
        region.ImageSubresource.MipLevel = 0;
        region.ImageSubresource.BaseArrayLayer = 0;
        region.ImageSubresource.LayerCount = 1;
        region.ImageOffset = new Offset3D() { X = 0, Y = 0, Z = 0};
        // Every slice of a volume, not only its first.
        region.ImageExtent = new Extent3D() {Width = description.Width, Height = Description.Height, Depth = description.Depth};

        commandBuffer.CopyBufferToImage(buffer, image, ImageLayout.TransferDstOptimal, 1, region);
        GraphicsDevice.EndSingleTimeCommand(commandBuffer);
    }

    // The copies of an NV12 rectangle - x, y, width and height even - whose pixels lie at offset as in memory, Y' rows
    // then CbCr rows: each plane's to its own, the CbCr plane a half of the rectangle each way.
    private protected static BufferImageCopy[] CopiesToPlanes(ulong offset, int x, int y, uint width, uint height) =>
    [
        CopyToPlane(ImageAspectFlagBits.Plane0Bit, offset, x, y, width, height),
        CopyToPlane(ImageAspectFlagBits.Plane1Bit, offset + (ulong)width * height, x / 2, y / 2, width / 2, height / 2)
    ];

    // The bytes NV12 pixels take: the Y' plane, then the CbCr plane of half as many rows.
    private protected static ulong Nv12Size(uint width, uint height) => (ulong)width * height * 3 / 2;

    private static ulong Nv12Size(TextureDescription description) => Nv12Size(description.Width, description.Height);

    // Of planes, NV12's pixels are uploaded alone, all of both planes; nothing of planes is read back or made of layers.
    private static void CheckPlanes(TextureDescription description, ulong given)
    {
        if (((SurfaceFormat)description.Format).PlaneCount == 1)
        {
            return;
        }

        if (description.Format != Format.G8_B8R8_2PLANE_420_UNORM || description.ArrayLayers > 1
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

    private void CopyBufferToLayers(VkBuffer buffer, VulkanImage image, TextureDescription description, ulong layerSize, int layerCount)
    {
        var commandBuffer = GraphicsDevice.BeginSingleTimeCommand();

        var regions = new BufferImageCopy[layerCount];
        for (var i = 0; i < layerCount; i++)
        {
            var region = new BufferImageCopy();
            region.BufferOffset = layerSize * (ulong)i;
            region.BufferRowLength = 0;
            region.BufferImageHeight = 0;
            region.ImageSubresource = new ImageSubresourceLayers();
            region.ImageSubresource.AspectMask = ImageAspectFlagBits.ColorBit;
            region.ImageSubresource.MipLevel = 0;
            region.ImageSubresource.BaseArrayLayer = (uint)i;
            region.ImageSubresource.LayerCount = 1;
            region.ImageOffset = new Offset3D { X = 0, Y = 0, Z = 0 };
            region.ImageExtent = new Extent3D { Width = description.Width, Height = description.Height, Depth = 1 };
            regions[i] = region;
        }

        commandBuffer.CopyBufferToImage(buffer, image, ImageLayout.TransferDstOptimal, (uint)layerCount, regions);
        GraphicsDevice.EndSingleTimeCommand(commandBuffer);
    }

    private void CopyImageToBuffer(VkBuffer buffer, uint layer, uint level, uint width, uint height)
    {
        var commandBuffer = GraphicsDevice.BeginSingleTimeCommand();
        RecordCopyToBuffer(commandBuffer, buffer, layer, level, width, height);
        GraphicsDevice.EndSingleTimeCommand(commandBuffer);
    }

    private void RecordCopyToBuffer(CommandBuffer commandBuffer, VkBuffer buffer, uint layer, uint level, uint width,
        uint height)
    {
        RefusePlanes("read back");
        var region = new BufferImageCopy();
        region.BufferOffset = 0;
        region.BufferRowLength = 0;
        region.BufferImageHeight = 0;
        region.ImageSubresource = new ImageSubresourceLayers();
        region.ImageSubresource.AspectMask = ImageAspectFlagBits.ColorBit;
        region.ImageSubresource.MipLevel = level;
        region.ImageSubresource.BaseArrayLayer = layer;
        region.ImageSubresource.LayerCount = 1;
        region.ImageOffset = new Offset3D() { X = 0, Y = 0, Z = 0};
        region.ImageExtent = new Extent3D() {Width = width, Height = height, Depth = 1};
            
        commandBuffer.CopyImageToBuffer(vulkanImage, ImageLayout, buffer, 1, region);
    }
        
    protected void Initialize()
    {
        CreateImage(Description, MemoryPropertyFlags.DeviceLocal, out vulkanImage, out vulkanImageMemory);
        CreateImageView(Description);
        if (GraphicsDevice.MainDevice.IsInDebugMode)
        {
            GraphicsDevice.SetObjectDebugName((ulong)VulkanImage.NativePointer, ObjectType.Image, Name);
        }
    }

    private ulong CheckLimits(TextureDescription description)
    {
        var limits = GraphicsDevice.Adapter.AdapterProperties.Limits;
        var cube = (description.Flags & ImageCreateFlagBits.CubeCompatibleBit) != 0;
        var (side, kind) = description.ImageType switch
        {
            ImageType._1d => (limits.MaxImageDimension1D, "1D"),
            ImageType._3d => (limits.MaxImageDimension3D, "3D"),
            _ when cube => (limits.MaxImageDimensionCube, "cube"),
            _ => (limits.MaxImageDimension2D, "2D")
        };
        var largest = Math.Max(description.Width, Math.Max(description.Height,
            description.ImageType == ImageType._3d ? description.Depth : 1));
        if (largest > side)
        {
            throw new NotSupportedException(
                $"A {kind} texture of {description.Width}×{description.Height} is past this device's {side} a side.");
        }

        var (halvedAcross, halvedDown) = description.Format switch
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

        if (cube && description.ArrayLayers > 6 && !GraphicsDevice.Adapter.SupportsImageCubeArray)
        {
            throw new NotSupportedException("This device makes no array of cubes.");
        }

        if (description.ArrayLayers > limits.MaxImageArrayLayers)
        {
            throw new NotSupportedException(
                $"A texture of {description.ArrayLayers} layers is past this device's {limits.MaxImageArrayLayers}.");
        }

        if (description.ImageTiling == ImageTiling.DrmFormatModifierExt)
        {
            return 0;
        }

        var result = GraphicsDevice.Adapter.Adapter.GetPhysicalDeviceImageFormatProperties(description.Format,
            description.ImageType, description.ImageTiling, description.Usage, description.Flags, out var format);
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

    protected void CreateImage(TextureDescription description, MemoryPropertyFlags memoryProperties, out VulkanImage image, out DeviceMemory imageMemory,
        object imagePNext = null, Func<VulkanImage, object> allocPNextFactory = null, Action allocationRefused = null,
        uint memoryTypeBits = uint.MaxValue)
    {
        var maxResourceSize = CheckLimits(description);
        var device = GraphicsDevice.LogicalDevice;
        var imageInfo = description.ToImageCreateInfo();
        if (imagePNext != null)
        {
            imageInfo.PNext = imagePNext;
        }
        var result = device.CreateImage(imageInfo, null, out image);
        if (result != Result.Success)
        {
            var message = $"failed to create image: {result}";
            throw result == Result.ErrorOutOfDeviceMemory
                ? new OutOfDeviceMemoryException(message)
                : new GraphicsEngineException(message);
        }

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

        var maxAllocation = GraphicsDevice.Adapter.MaxMemoryAllocationSize;
        if (maxAllocation != 0 && memRequirements.Size > maxAllocation)
        {
            throw new NotSupportedException(
                $"A {description.Format} texture of {description.Width}×{description.Height}×{description.Depth} and " +
                $"{description.ArrayLayers} layers takes {(ulong)memRequirements.Size} bytes, past this device's " +
                $"{maxAllocation} for one allocation.");
        }

        TotalSizeInBytes = CalculateTextureSize(description.Width,
            description.Height,
            description.Depth,
            description.MipLevels,
            (uint)description.Format.SizeOfInBytes())
            * (description.ImageType == ImageType._3d ? 1 : Math.Max(1, description.ArrayLayers));

        var imported = memoryTypeBits != uint.MaxValue;
        if (!GraphicsDevice.Adapter.TryFindMemoryIndex(typeBits, memoryProperties, out var typeIndex) && imported)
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

        var allocResult = GraphicsDevice.MainDevice.AllocateMemory(allocInfo, out imageMemory);
        if (allocResult != Result.Success)
        {
            allocationRefused?.Invoke();
            var mb = memRequirements.Size / (1024.0 * 1024.0);
            Serilog.Log.Logger.Error("[MEM] texture '{Name}' {Width}x{Height}x{Layers} {Format}: {Size:F1} MB refused ({Result})",
                Name, description.Width, description.Height, description.ArrayLayers, description.Format, mb, allocResult);
            var message = $"failed to allocate image memory: {allocResult}. Requested {mb:F1} MB " +
                          $"(memoryTypeIndex {allocInfo.MemoryTypeIndex}, typeBits 0x{memRequirements.MemoryTypeBits:X}); " +
                          $"image {description.Width}x{description.Height} {description.Format} " +
                          $"samples={description.Samples} mips={description.MipLevels}.";
            throw allocResult == Result.ErrorOutOfDeviceMemory
                ? new OutOfDeviceMemoryException(message)
                : new GraphicsEngineException(message);
        }

        device.BindImageMemory(image, imageMemory, 0);
        ImageLayout = imageInfo.InitialLayout;
        _imageMemoryBytes = memRequirements.Size;
        GraphicsDevice.MainDevice.CountImageBytes((long)_imageMemoryBytes);
        if (memRequirements.Size >= LoggedImageBytes)
        {
            Serilog.Log.Logger.Debug("[MEM] texture '{Name}' {Width}x{Height}x{Layers} {Format}: {Size:F1} MB",
                Name, description.Width, description.Height, description.ArrayLayers, description.Format,
                memRequirements.Size / (1024.0 * 1024.0));
        }
    }

    // An image this large is named in the log as it is made: the ones that add up to what the device holds.
    private const ulong LoggedImageBytes = 16UL << 20;

    private ulong _imageMemoryBytes;

    public override ulong DeviceMemoryBytes => _imageMemoryBytes;

    protected void CreateImageView(TextureDescription description)
    {
        var createInfo = new ImageViewCreateInfo();
        createInfo.Image = VulkanImage;
        createInfo.ViewType = description.Dimension switch
        {
            TextureDimension.Texture1D => description.ArrayLayers > 1 ? ImageViewType._1dArray : ImageViewType._1d,
            TextureDimension.Texture2D => description.ArrayLayers > 1 ? ImageViewType._2dArray : ImageViewType._2d,
            TextureDimension.TextureCube => description.ArrayLayers > 6 ? ImageViewType.CubeArray : ImageViewType.Cube,
            _ => ImageViewType._3d
        };
        createInfo.Format = SurfaceFormat;
        var componentMapping = new ComponentMapping
        {
            R = ComponentSwizzle.Identity,
            G = ComponentSwizzle.Identity,
            B = ComponentSwizzle.Identity,
            A = ComponentSwizzle.Identity
        };
        createInfo.Components = componentMapping;
        var subresourceRange = new ImageSubresourceRange
        {
            AspectMask = description.ImageAspect,
            BaseMipLevel = 0,
            LevelCount = Math.Max(1u, description.MipLevels),
            BaseArrayLayer = 0,
            LayerCount = description.ArrayLayers > 1 ? description.ArrayLayers : 1
        };
        createInfo.SubresourceRange = subresourceRange;
        if (description.YCbCrConversion is { } conversion)
        {
            _conversion = CreateConversion(GraphicsDevice, conversion);
            createInfo.PNext = new SamplerYcbcrConversionInfo { Conversion = _conversion };
        }

        ImageView = GraphicsDevice.LogicalDevice.CreateImageView(createInfo);
        Info = createInfo;
    }

    /// <summary>The conversion it is turned to RGB by as it is sampled - through a texture-with-sampler parameter only; null
    /// for a texture that is not of Y'CbCr.</summary>
    public YCbCrConversion YCbCrConversion => Description.YCbCrConversion;

    /// <summary>The descriptors a combined image sampler of <paramref name="conversion"/> takes in a row on
    /// <paramref name="device"/> (combinedImageSamplerDescriptorCount); at least one.</summary>
    internal static uint DescriptorCountOf(IGraphicsDevice device, YCbCrConversion conversion)
    {
        var asked = new SamplerYcbcrConversionImageFormatProperties();
        var properties = new ImageFormatProperties2 { PNext = asked };
        var result = device.Adapter.Adapter.GetPhysicalDeviceImageFormatProperties2(new PhysicalDeviceImageFormatInfo2
        {
            Format = conversion.Format,
            Type = ImageType._2d,
            Tiling = ImageTiling.Optimal,
            Usage = ImageUsageFlagBits.SampledBit
        }, ref properties);
        return result == Result.Success ? Math.Max(1u, asked.CombinedImageSamplerDescriptorCount) : 1u;
    }

    /// <summary>A Vulkan conversion of <paramref name="conversion"/> on <paramref name="device"/>: the texture's view's and
    /// the sampler's of the shaders that read it are made alike, as Vulkan asks.</summary>
    /// <exception cref="NotSupportedException">The device converts no texture, or none of that format.</exception>
    internal static SamplerYcbcrConversion CreateConversion(IGraphicsDevice device, YCbCrConversion conversion)
    {
        var result = device.LogicalDevice.CreateSamplerYcbcrConversion(ConversionInfoOf(device, conversion, out _), null,
            out var made);
        if (result != Result.Success)
        {
            throw new GraphicsEngineException($"Could not make the Y'CbCr conversion {conversion}: {result}");
        }

        return made;
    }

    /// <summary>The sampler a shader reads a texture of <paramref name="conversion"/> with, its Vulkan conversion
    /// <paramref name="made"/> by <see cref="CreateConversion"/>: clamped at the edges, filtered as the chroma is.</summary>
    internal static SamplerCreateInfo YCbCrSamplerInfoOf(IGraphicsDevice device, YCbCrConversion conversion,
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

    // The conversion as the device can do it: chroma of video sited as MPEG-2 and later standards site it - at the left
    // of its pixels, between their rows - where the format allows it, filtered linearly where it allows that.
    private static SamplerYcbcrConversionCreateInfo ConversionInfoOf(IGraphicsDevice device, YCbCrConversion conversion,
        out Filter filter)
    {
        var adapter = device.Adapter;
        if (!adapter.SupportsYCbCrConversion)
        {
            throw new NotSupportedException(
                $"{adapter.AdapterProperties.DeviceName} turns no Y'CbCr texture to RGB as it samples it.");
        }

        adapter.Adapter.GetPhysicalDeviceFormatProperties(conversion.Format, out var properties);
        var features = properties.OptimalTilingFeatures;
        var midpoint = (features & FormatFeatureFlagBits.MidpointChromaSamplesBit) != 0;
        var cosited = (features & FormatFeatureFlagBits.CositedChromaSamplesBit) != 0;
        if ((features & FormatFeatureFlagBits.SampledImageBit) == 0 || !midpoint && !cosited)
        {
            throw new NotSupportedException(
                $"{adapter.AdapterProperties.DeviceName} samples no {conversion.Format.Value} texture as Y'CbCr.");
        }

        var linear = (features & FormatFeatureFlagBits.SampledImageYcbcrConversionLinearFilterBit) != 0
                     && (features & FormatFeatureFlagBits.SampledImageFilterLinearBit) != 0;
        filter = linear ? Filter.Linear : Filter.Nearest;
        return new SamplerYcbcrConversionCreateInfo
        {
            Format = conversion.Format,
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

    private ImageViewCreateInfo[] _levelInfos;
    private ImageView[] _levelViews;

    /// <summary>A view of ONE mip level, made on first use and kept. The texture's own view spans every level, which is
    /// what SAMPLING wants; writing into a level - a blur pyramid filled by a shader, a target attached per level -
    /// needs a view that is exactly that level and nothing else. A cube's level: an array of its faces.</summary>
    public ImageView GetLevelView(uint level)
    {
        var levels = Math.Max(1u, Description.MipLevels);
        if (level >= levels) level = levels - 1;

        _levelViews ??= new ImageView[levels];
        _levelInfos ??= new ImageViewCreateInfo[levels];
        if (_levelViews[level] != null) return _levelViews[level];

        var info = new ImageViewCreateInfo
        {
            Image = GetImage(),
            ViewType = Info.ViewType is ImageViewType.Cube or ImageViewType.CubeArray ? ImageViewType._2dArray : Info.ViewType,
            Format = Info.Format,
            Components = Info.Components,
            PNext = Info.PNext,
            SubresourceRange = new ImageSubresourceRange
            {
                AspectMask = Description.ImageAspect,
                BaseMipLevel = level,
                LevelCount = 1,
                BaseArrayLayer = 0,
                LayerCount = Description.ArrayLayers > 1 ? Description.ArrayLayers : 1
            }
        };

        _levelInfos[level] = info;
        _levelViews[level] = GraphicsDevice.LogicalDevice.CreateImageView(info);
        return _levelViews[level];
    }

    /// <summary>The create-info of <see cref="GetLevelView"/>'s view - what a descriptor write is handed.</summary>
    public ImageViewCreateInfo GetLevelViewInfo(uint level)
    {
        GetLevelView(level);
        return _levelInfos[Math.Min(level, (uint)_levelInfos.Length - 1)];
    }

    private Texture[] _levelTextures;

    /// <summary>One mip level as a texture of its own, shader-read-only, disposed with this texture: what a shader reads
    /// while another level of the same image is drawn into.</summary>
    public Texture GetLevelTexture(uint level)
    {
        var levels = Math.Max(1u, Description.MipLevels);
        if (level >= levels) level = levels - 1;

        _levelTextures ??= new Texture[levels];
        if (_levelTextures[level] is not { IsDisposed: false })
        {
            _levelTextures[level] = new LevelTexture(this, level);
        }

        return _levelTextures[level];
    }

    /// <summary>Whether this texture is a view onto another texture's image rather than the owner of one.</summary>
    internal virtual bool SharesItsImage => false;

    private sealed class LevelTexture : Texture
    {
        internal override bool SharesItsImage => true;

        public LevelTexture(Texture image, uint level)
            : base(image.GraphicsDevice, image.GetImage(), LevelDescription(image.Description, level), 0, image.Name)
        {
            ImageView = image.GetLevelView(level);
            Info = image.GetLevelViewInfo(level);
        }

        private static TextureDescription LevelDescription(TextureDescription description, uint level)
        {
            description.Width = Math.Max(1u, description.Width >> (int)level);
            description.Height = Math.Max(1u, description.Height >> (int)level);
            description.MipLevels = 1;
            description.DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal;
            return description;
        }

        protected override void Dispose(bool disposeManaged)
        {
            ImageView = null;
            base.Dispose(disposeManaged);
        }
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
        /*
         * Math.Max function selects the largest dimension.
         * Math.Log2 function calculates how many times that dimension can be divided by 2.
         * Math.Floor function handles cases where the largest dimension is not a power of 2.
         * 1 is added so that the original image has a mip level.
         */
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

        if (description.Usage.HasFlag(ImageUsageFlagBits.ColorAttachmentBit))
        {
            return new RenderTarget(graphicsDevice, description, name);
        }
        else if (description.Usage.HasFlag(ImageUsageFlagBits.DepthStencilAttachmentBit))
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
        ImageUsageFlagBits usage = ImageUsageFlagBits.SampledBit, 
        ImageLayout desiredLayout = ImageLayout.ShaderReadOnlyOptimal)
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
        ImageUsageFlagBits usage = ImageUsageFlagBits.SampledBit,
        ImageLayout desiredLayout = ImageLayout.ShaderReadOnlyOptimal)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(layers);
        if (layers.Count == 0) throw new ArgumentException("An array texture needs at least one layer.", nameof(layers));

        return new Texture(graphicsDevice, description, layers, usage | description.Usage, desiredLayout);
    }

    public static Texture CreateFrom(
        IGraphicsDevice graphicsDevice,
        VulkanImage vulkanImage,
        TextureDescription description, 
        ImageUsageFlagBits usage = ImageUsageFlagBits.SampledBit,
        string name = "")
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);

        return new Texture(graphicsDevice, vulkanImage, description, usage, name);
    }

    /// <summary>
    /// Loads a texture from a stream.
    /// </summary>
    /// <param name="device">The <see cref="VulkanGraphicsDevice"/>.</param>
    /// <param name="stream">The stream to load the texture from.</param>
    /// <param name="usage">Texture flags</param>
    /// <param name="initialLayout">Resource usage</param>
    /// <returns>A <see cref="Texture"/></returns>
    public static Texture Load(VulkanGraphicsDevice device, Stream stream, ImageUsageFlagBits usage = ImageUsageFlagBits.SampledBit, ImageLayout initialLayout = ImageLayout.ShaderReadOnlyOptimal)
    {
        var image = BitmapLoader.Load(stream);
        return new Texture(device, image, usage, initialLayout);
    }

    /// <summary>A picture read from <paramref name="stream"/> as a texture a scene samples, as
    /// <paramref name="options"/> say: in its color space, with its mip levels made on the GPU or not.</summary>
    public static Texture Load(VulkanGraphicsDevice device, Stream stream, TextureLoadOptions options)
    {
        var image = BitmapLoader.Load(stream);
        return new Texture(device, image, ImageUsageFlagBits.SampledBit, ImageLayout.ShaderReadOnlyOptimal,
            options.GenerateMipmaps, options.ColorSpace == TextureColorSpace.Srgb);
    }

    /// <summary>A picture read from <paramref name="filePath"/> as a texture a scene samples, as
    /// <paramref name="options"/> say.</summary>
    public static Texture Load(VulkanGraphicsDevice device, string filePath, TextureLoadOptions options)
    {
        var image = BitmapLoader.Load(filePath);
        return new Texture(device, image, ImageUsageFlagBits.SampledBit, ImageLayout.ShaderReadOnlyOptimal,
            options.GenerateMipmaps, options.ColorSpace == TextureColorSpace.Srgb);
    }

    // A copy of RGBA pixels of 16 bits a channel, each color decoded from sRGB into linear light; the alpha as it is.
    private static byte[] LinearOfSrgb16Pixels(byte[] pixels)
    {
        var decoded = (byte[])pixels.Clone();
        DecodeSrgb16(decoded);
        return decoded;
    }

    // RGBA pixels of 16 bits a channel decoded where they are: each color from sRGB into linear light, the alpha kept.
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

    // The sRGB format of the same bytes; a format with none - more than eight bits a channel, or data - as it is: a
    // picture of colors of 16 bits a channel has its pixels decoded as they are copied.
    private static Format SrgbOf(Format format) => format switch
    {
        Format.R8_UNORM => Format.R8_SRGB,
        Format.R8G8_UNORM => Format.R8G8_SRGB,
        Format.R8G8B8_UNORM => Format.R8G8B8_SRGB,
        Format.B8G8R8_UNORM => Format.B8G8R8_SRGB,
        Format.R8G8B8A8_UNORM => Format.R8G8B8A8_SRGB,
        Format.B8G8R8A8_UNORM => Format.B8G8R8A8_SRGB,
        Format.A8B8G8R8_UNORM_PACK32 => Format.A8B8G8R8_SRGB_PACK32,
        Format.BC1_RGB_UNORM_BLOCK => Format.BC1_RGB_SRGB_BLOCK,
        Format.BC1_RGBA_UNORM_BLOCK => Format.BC1_RGBA_SRGB_BLOCK,
        Format.BC2_UNORM_BLOCK => Format.BC2_SRGB_BLOCK,
        Format.BC3_UNORM_BLOCK => Format.BC3_SRGB_BLOCK,
        Format.BC7_UNORM_BLOCK => Format.BC7_SRGB_BLOCK,
        _ => format
    };

    /// <summary>
    /// Loads a texture from a file.
    /// </summary>
    /// <param name="device">Specify the <see cref="VulkanGraphicsDevice"/> used to load and create a texture from a file.</param>
    /// <param name="filePath">The file to load the texture from.</param>
    /// <param name="usage">Resource usage</param>
    /// <param name="layout">Desired image layout</param>
    /// <returns>A <see cref="Texture"/></returns>
    public static Texture Load(VulkanGraphicsDevice device, String filePath, ImageUsageFlagBits usage = ImageUsageFlagBits.SampledBit, ImageLayout layout = ImageLayout.ShaderReadOnlyOptimal)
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

    public VulkanImage GetImage()
    {
        return VulkanImage;
    }

    public ImageView GetImageView()
    {
        return ImageView;
    }

    public void SetImageView(ImageView imageView)
    {
        ImageView = imageView;
    }

    public void Save(string path, ImageFileType fileType)
    {
        var img = Image.New2D(Width, Height, 1, Description.Format);
        CopyTo(img);
        img.Save(path, fileType);
    }

    private Image _rawImage;

    /// <summary>Writes the texture's bytes as they are to <paramref name="path"/>, no swap, no encoding.</summary>
    public void SaveRaw(string path)
    {
        if (_rawImage == null || _rawImage.Description.Width != Width || _rawImage.Description.Height != Height)
        {
            _rawImage?.Dispose();
            _rawImage = ToDispose(Image.New2D(Width, Height, 1, Description.Format));
        }
        CopyTo(_rawImage);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        fs.Write(new ReadOnlySpan<byte>((void*)_rawImage.DataPointer, (int)_rawImage.TotalSizeInBytes));
    }

    public Image ToImage(uint layer = 0, uint level = 0)
    {
        if (level >= Description.MipLevels)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level,
                $"The texture has {Description.MipLevels} mip levels.");
        }

        var img = Image.New2D(Math.Max(1, Width >> (int)level), Math.Max(1, Height >> (int)level), 1, Description.Format);
        CopyTo(img, layer, level);
        lock (_stagingLock)
        {
            ReleaseStagingBuffer();
        }

        return img;
    }

    public void CopyTo(Image destination, uint layer = 0, uint level = 0)
    {
        RefusePlanes("read back");
        if (GraphicsDevice.Adapter.SupportsHostImageCopy &&
            Description.Usage.HasFlag(ImageUsageFlagBits.HostTransferBit))
        {
            CopyImageToHostMemory(destination, layer, level);
        }
        else
        {
            CopyImageThroughStagingBuffer(destination, layer, level);
        }
    }

    private void CopyImageToHostMemory(Image destination, uint layer, uint level)
    {
        var rests = RestingLayout;
        this.TransitionImageLayout(ImageLayout.General);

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
            SrcImage = this,
            SrcImageLayout = ImageLayout.General,
            RegionCount = 1,
            PRegions = new[] { region }
        };

        GraphicsDevice.LogicalDevice.CopyImageToMemory(copy);
        this.TransitionImageLayout(rests);
    }

    // The layout it has when nothing is being done to it: of one that took its layout from its content, the one it has.
    private ImageLayout RestingLayout => Description.DesiredImageLayout == ImageLayout.Undefined
        ? ImageLayout
        : Description.DesiredImageLayout;

    private void CopyImageThroughStagingBuffer(Image destination, uint layer, uint level)
    {
        lock (_stagingLock)
        {
            ObjectDisposedException.ThrowIf(_readBackGone, this);
            CopyThroughCachedStagingBuffer(destination, layer, level);
        }
    }

    private void CopyThroughCachedStagingBuffer(Image destination, uint layer, uint level)
    {
        var size = destination.TotalSizeInBytes;
        if (_stagingBuffer == null || _stagingSize < size)
        {
            ReleaseStagingBuffer();
            // Held only once whole: a buffer whose memory failed is destroyed and must not stay to be released again.
            CreateBuffer(size, BufferUsageFlagBits.TransferSrcBit | BufferUsageFlagBits.TransferDstBit, GetStagingMemory(),
                out var buffer, out var memory);
            nuint data;
            try
            {
                data = GraphicsDevice.MapMemory(memory, 0, size, 0);
            }
            catch
            {
                GraphicsDevice.Destroy(buffer);
                GraphicsDevice.Destroy(memory);
                throw;
            }

            _stagingBuffer = buffer;
            _stagingMemory = memory;
            _stagingData = data;
            _stagingSize = size;
            GraphicsDevice.MainDevice.CountStagingBytes((long)size);
        }

        var commandBuffer = GraphicsDevice.BeginSingleTimeCommand();
        var rests = RestingLayout;
        this.RecordLayoutTransition(commandBuffer, ImageLayout.TransferSrcOptimal);
        RecordCopyToBuffer(commandBuffer, _stagingBuffer, layer, level, destination.Description.Width,
            destination.Description.Height);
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
        this.RecordLayoutTransition(commandBuffer, rests);
        GraphicsDevice.EndSingleTimeCommand(commandBuffer);
        System.Buffer.MemoryCopy((void*)_stagingData, destination.DataPointer.ToPointer(), size, size);
    }

    private void ReleaseStagingBuffer()
    {
        if (_stagingBuffer == null)
        {
            return;
        }

        GraphicsDevice.MainDevice.CountStagingBytes(-(long)_stagingSize);
        GraphicsDevice.UnmapMemory(_stagingMemory);
        GraphicsDevice.Destroy(_stagingBuffer);
        GraphicsDevice.Destroy(_stagingMemory);
        _stagingBuffer = null;
        _stagingMemory = null;
        _stagingData = 0;
        _stagingSize = 0;
    }

    private MemoryPropertyFlags GetStagingMemory()
    {
        const MemoryPropertyFlags cached = MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent | MemoryPropertyFlags.HostCached;
        var types = GraphicsDevice.Adapter.Adapter.GetPhysicalDeviceMemoryProperties();
        for (var i = 0; i < types.MemoryTypeCount; i++)
        {
            if (((MemoryPropertyFlags)types.MemoryTypes.Span[i].PropertyFlags).HasFlag(cached))
            {
                return cached;
            }
        }

        return MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent;
    }

    public ImageViewCreateInfo Info { get; private set; }

    public static implicit operator VulkanImage (Texture texture)
    {
        return texture.VulkanImage;
    }

    public static implicit operator ImageView(Texture texture)
    {
        return texture.ImageView;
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

        if (_levelViews != null)
        {
            foreach (var levelView in _levelViews)
            {
                GraphicsDevice.Destroy(levelView);
            }

            _levelViews = null;
            _levelInfos = null;
        }

        lock (_stagingLock)
        {
            // A read-back holding the lock copies from an image still there; one coming after finds it gone.
            _readBackGone = true;
            ReleaseStagingBuffer();
            GraphicsDevice.Destroy(ImageView);
            if (_disposeImage)
            {
                GraphicsDevice.Destroy(VulkanImage);
            }

            if (_conversion != null)
            {
                GraphicsDevice.LogicalDevice.DestroySamplerYcbcrConversion(_conversion);
                _conversion = null;
            }
        }

        if (ImageMemory != null && _imageMemoryBytes > 0)
        {
            GraphicsDevice.MainDevice.CountImageBytes(-(long)_imageMemoryBytes);
            _imageMemoryBytes = 0;
        }

        GraphicsDevice.Destroy(ImageMemory);

        base.Dispose(disposeManaged);
    }
        
    static ulong CalculateTextureSize(uint width, uint height, uint depth, uint mipLevels, uint blockSize)
    {
        ulong totalSize = 0;

        for (uint level = 0; level < mipLevels; level++)
        {
            uint mipWidth = Math.Max(1u, width >> (int)level);
            uint mipHeight = Math.Max(1u, height >> (int)level);
            uint mipDepth = Math.Max(1u, depth >> (int)level);

            ulong levelSize = (ulong)(mipWidth * mipHeight * mipDepth) * blockSize;
            totalSize += levelSize;
        }

        return totalSize;
    }
}