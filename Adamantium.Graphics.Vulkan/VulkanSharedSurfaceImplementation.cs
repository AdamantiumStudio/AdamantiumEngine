using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Win32;
using Adamantium.Vulkan.Core;
using Adamantium.Vulkan.Windows;
using VulkanImage = Adamantium.Vulkan.Core.Image;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The Vulkan side of a shared surface: its image, timeline semaphores and handles.</summary>
internal sealed unsafe class VulkanSharedSurfaceImplementation : ISharedSurfaceImplementation
{
    internal const TextureUsage ImportedTextureUsage = TextureUsage.CopySource | TextureUsage.Sampled;
    private const ulong MaxWriteBytes = int.MaxValue;
    private const int MaxImportedDmaBufs = 4;
    private const uint QueueFamilyExternal = ~1u;
    private const uint QueueFamilyForeign = ~2u;

    private readonly VulkanGraphicsDevice _device;
    private readonly SharedSurfaceKind _kind;
    private readonly SharedHandleType _handleType;
    private readonly SharedSurfaceDescriptor _imported;
    private readonly VulkanSharedSurfaceImplementation _producer;
    private readonly List<ImportedDmaBuf> _dmaBufs = [];
    private ITexture _surface;
    private Semaphore _produceSemaphore;
    private Semaphore _consumeSemaphore;
    private bool _ownsHandles;
    private bool _useFd;
    private IntPtr _memoryHandle;
    private IntPtr _produceHandle;
    private IntPtr _consumeHandle;
    private ulong _consumeSignaled;
    private IBuffer _writeStaging;
    private ulong _lastWritten;

    private static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    internal static SharedHandleType DefaultHandleType =>
        IsWindows ? SharedHandleType.OpaqueWin32 : SharedHandleType.OpaqueFd;

    public Semaphore ProduceSemaphore => _produceSemaphore;

    public Semaphore ConsumeSemaphore => _consumeSemaphore;

    public ulong ProduceValue => GetCounter(_produceSemaphore);

    public ulong ConsumeValue => GetCounter(_consumeSemaphore);

    public bool TakesHostFrames => false;

    internal int ImportedDmaBufCount => _dmaBufs.Count;

    /// <summary>The side of a surface of <paramref name="kind"/>; an imported one by <paramref name="imported"/>.</summary>
    public VulkanSharedSurfaceImplementation(VulkanGraphicsDevice device, SharedSurfaceKind kind,
        SharedHandleType handleType, SharedSurfaceDescriptor imported = null)
    {
        _device = device;
        _kind = kind;
        _handleType = handleType;
        _imported = imported;
        _useFd = IsFdHandle(handleType);
    }

    private VulkanSharedSurfaceImplementation(VulkanGraphicsDevice device, VulkanSharedSurfaceImplementation producer)
    {
        _device = device;
        _kind = SharedSurfaceKind.Taken;
        _producer = producer;
        _produceSemaphore = producer._produceSemaphore;
        _consumeSemaphore = producer._consumeSemaphore;
    }

    public ITextureImplementation CreateImage(ITexture surface)
    {
        _surface = surface;
        switch (_kind)
        {
            case SharedSurfaceKind.Taken:
                return VulkanTextureImplementation.Borrow(_device, surface, _producer._surface.GetImage(), false);
            case SharedSurfaceKind.Exported:
            {
                var memHandleType = ToMemoryHandleType(_handleType);
                return VulkanTextureImplementation.CreateExternal(_device, surface,
                    new ExternalMemoryImageCreateInfo { HandleTypes = memHandleType },
                    image => new ExportMemoryAllocateInfo
                    {
                        HandleTypes = memHandleType,
                        PNext = new MemoryDedicatedAllocateInfo { Image = image }
                    }, null, uint.MaxValue);
            }
            case SharedSurfaceKind.Imported:
                return CreateImportedImage(surface);
            default:
                return VulkanTextureImplementation.CreateExternal(_device, surface, null, null, null, uint.MaxValue);
        }
    }

    public void Open(SharedSurfaceDescriptor descriptor)
    {
        switch (_kind)
        {
            case SharedSurfaceKind.InDevice:
                _surface.TransitionImageLayout(TextureLayout.ShaderRead);
                _produceSemaphore = _device.CreateTimelineSemaphore();
                _consumeSemaphore = _device.CreateTimelineSemaphore();
                break;
            case SharedSurfaceKind.Exported:
                OpenExported(descriptor);
                break;
            case SharedSurfaceKind.Imported:
                AcquireFromProducer();
                if (descriptor.ProduceSemaphoreHandle != IntPtr.Zero)
                {
                    _produceSemaphore = ImportSemaphore(descriptor.ProduceSemaphoreHandle);
                }

                if (descriptor.ConsumeSemaphoreHandle != IntPtr.Zero)
                {
                    _consumeSemaphore = ImportSemaphore(descriptor.ConsumeSemaphoreHandle);
                }

                break;
        }
    }

    public ISharedSurfaceImplementation Take(IGraphicsDevice device)
    {
        if (!ReferenceEquals(_device.MainDevice, device.MainDevice))
        {
            throw new NotSupportedException("The surface was made on another logical device; a surface shared across " +
                                            "devices goes through handles (CreateExportable).");
        }

        return new VulkanSharedSurfaceImplementation(_device.MainDevice.DeviceOf(device), this);
    }

    public bool WaitConsumed(ulong value, TimeSpan timeout) => WaitFor(_consumeSemaphore, value, timeout);

    public bool WaitProduced(ulong value, TimeSpan timeout) => WaitFor(_produceSemaphore, value, timeout);

    private bool WaitFor(Semaphore timeline, ulong value, TimeSpan timeout)
    {
        if (timeline == null || value == 0) return true;

        var wait = new SemaphoreWaitInfo
        {
            SemaphoreCount = 1,
            PSemaphores = new[] { timeline },
            PValues = new[] { value }
        };
        return _device.LogicalDevice.WaitSemaphores(wait, (ulong)timeout.Ticks * 100) == Result.Success;
    }

    public ulong CopyNewestHostFrame(IGraphicsDevice device) => 0;

    public void CopyFrameAndRelease(IGraphicsDevice graphicsDevice, ulong frame, ITexture copy,
        IReadOnlyList<ISharedSurfaceImplementation> ring)
    {
        var device = _device.MainDevice.DeviceOf(graphicsDevice);
        var released = new List<SemaphoreSignal>(ring.Count);
        foreach (var item in ring)
        {
            var surface = (VulkanSharedSurfaceImplementation)item;
            var produced = ReferenceEquals(surface, this) ? frame : surface.ProduceValue;
            var through = produced <= frame ? produced : 0;
            if (through > surface._consumeSignaled && surface._consumeSemaphore != null)
            {
                surface._consumeSignaled = through;
                released.Add(new SemaphoreSignal(surface._consumeSemaphore, through));
            }
        }

        device.SubmitAside(commandBuffer => RecordCopy(device, commandBuffer, copy),
            _produceSemaphore, PipelineStageFlagBits2.AllTransferBit, frame, released);
    }

    public void CopyInFrame(IGraphicsDevice graphicsDevice, ITexture frame, ulong givenBack, ulong value)
    {
        var device = _device.MainDevice.DeviceOf(graphicsDevice);
        if (givenBack > 0)
        {
            device.AddWaitSemaphore(_consumeSemaphore, PipelineStageFlagBits2.AllTransferBit, givenBack);
        }

        device.RecordSharedSurfaceCopy(frame, _surface);
        device.AddSignalSemaphore(_produceSemaphore, value);
    }

    public bool Write(IGraphicsDevice graphicsDevice, IReadOnlyList<TextureRegionUpdate> regions, ulong frame)
    {
        var device = _device.MainDevice.DeviceOf(graphicsDevice);
        CheckWritable(device, frame);
        if (regions.Count == 0)
        {
            return false;
        }

        var format = _surface.SurfaceFormat;
        var pixelSize = format.SizeInBytes;
        var planar = format.PlaneCount > 1;
        ulong total = 0;
        foreach (var region in regions)
        {
            VulkanGraphicsDevice.CheckRegion(_surface, region, inPlanes: true);
            total += (ulong)region.Pixels.Length;
        }

        if (total > MaxWriteBytes)
        {
            throw new ArgumentException($"{total} bytes at once is more than the {MaxWriteBytes} a write takes.",
                nameof(regions));
        }

        if (_writeStaging == null || _writeStaging.TotalSize < total)
        {
            _writeStaging?.Dispose();
            var (width, height) = (_surface.Width, _surface.Height);
            var whole = planar ? Nv12Size(width, height) : (ulong)width * height * (ulong)pixelSize;
            _writeStaging = Buffer.New(device, Math.Max(total, whole),
                BufferUsageFlags.TransferSrc, MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent);
        }

        var copies = new BufferImageCopy[planar ? regions.Count * 2 : regions.Count];
        ulong offset = 0;
        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            _writeStaging.SetData(region.Pixels.Span, (uint)offset);
            if (planar)
            {
                VulkanTextureImplementation.CopiesToPlanes(offset, region.X, region.Y, region.Width, region.Height)
                    .CopyTo(copies, i * 2);
                offset += (ulong)region.Pixels.Length;
                continue;
            }

            copies[i] = new BufferImageCopy
            {
                BufferOffset = offset,
                BufferRowLength = region.Width,
                BufferImageHeight = region.Height,
                ImageSubresource = new ImageSubresourceLayers { AspectMask = ImageAspectFlagBits.ColorBit, LayerCount = 1 },
                ImageOffset = new Offset3D { X = region.X, Y = region.Y, Z = 0 },
                ImageExtent = new Extent3D { Width = region.Width, Height = region.Height, Depth = 1 },
            };
            offset += (ulong)region.Pixels.Length;
        }

        var staging = _writeStaging;
        Submitted(device.SubmitAside(commandBuffer => RecordWrite(device, commandBuffer, staging, copies),
            _consumeSemaphore, PipelineStageFlagBits2.AllTransferBit, _lastWritten,
            [new SemaphoreSignal(_produceSemaphore, frame)]), frame);
        return true;
    }

    public bool CopyFrom(IGraphicsDevice graphicsDevice, IntPtr handle, SharedHandleType handleType, uint width,
        uint height, IReadOnlyList<Rectangle<int>> regions, ulong frame)
    {
        var device = _device.MainDevice.DeviceOf(graphicsDevice);
        CheckWritable(device, frame);
        var copies = ClampCopies(regions, width, height, out var count);
        if (count == 0)
        {
            return false;
        }

        using var source = ImportTexture(device, handle, handleType, width, height);
        CopyFromImported(device, source, QueueFamilyExternal, ImageLayout.Undefined, copies, count, frame);
        return true;
    }

    public bool CopyFrom(IGraphicsDevice graphicsDevice, ReadOnlySpan<DmaBufPlane> planes, ulong modifier, uint width,
        uint height, IReadOnlyList<Rectangle<int>> regions, ulong frame)
    {
        var device = _device.MainDevice.DeviceOf(graphicsDevice);
        CheckWritable(device, frame);
        var copies = ClampCopies(regions, width, height, out var count);
        if (count == 0)
        {
            return false;
        }

        var source = ImportOrReuseDmaBuf(device, planes, modifier, width, height, out var cached);
        var family = device.MainDevice.IsExtensionEnabled(Constants.VK_EXT_QUEUE_FAMILY_FOREIGN_EXTENSION_NAME)
            ? QueueFamilyForeign
            : QueueFamilyExternal;
        var drawn = ImportPendingWrites(device, planes[0].Fd);
        try
        {
            CopyFromImported(device, source, family, ImageLayout.General, copies, count, frame, drawn, giveBack: true);
        }
        finally
        {
            if (drawn != null)
            {
                device.LogicalDevice.DestroySemaphore(drawn);
            }

            if (!cached)
            {
                source.Dispose();
            }
        }

        return true;
    }

    /// <summary>The pending writes on a DMA-BUF as a semaphore to wait for; null where nothing can say.</summary>
    internal static Semaphore ImportPendingWrites(VulkanGraphicsDevice device, int fd)
    {
        if (!device.MainDevice.IsExtensionEnabled(Constants.VK_KHR_EXTERNAL_SEMAPHORE_FD_EXTENSION_NAME)
            || (device.Adapter.GetBinarySemaphoreFeatures(ExternalSemaphoreHandleTypeFlagBits.SyncFdBit)
                & ExternalSemaphoreFeatureFlagBits.ImportableBit) == 0)
        {
            return null;
        }

        var syncFile = PosixInterop.ExportDmaBufSyncFile(fd);
        if (syncFile < 0)
        {
            return null;
        }

        var logical = device.LogicalDevice;
        if (logical.CreateSemaphore(new SemaphoreCreateInfo(), null, out var semaphore) != Result.Success)
        {
            PosixInterop.Close(syncFile);
            return null;
        }

        if (logical.ImportSemaphoreFdKHR(new ImportSemaphoreFdInfoKHR
            {
                Semaphore = semaphore,
                Flags = SemaphoreImportFlagBits.TemporaryBit,
                HandleType = ExternalSemaphoreHandleTypeFlagBits.SyncFdBit,
                Fd = syncFile
            }) != Result.Success)
        {
            PosixInterop.Close(syncFile);
            logical.DestroySemaphore(semaphore);
            return null;
        }

        return semaphore;
    }

    /// <summary>Whether another API's texture shared through <paramref name="handleType"/> is copied from.</summary>
    internal static bool CanCopyFrom(VulkanGraphicsDevice device, SharedHandleType handleType, SurfaceFormat format)
    {
        if (handleType == SharedHandleType.DmaBuf)
        {
            return OperatingSystem.IsLinux()
                   && device.MainDevice.IsExtensionEnabled(Constants.VK_KHR_EXTERNAL_MEMORY_FD_EXTENSION_NAME)
                   && device.MainDevice.IsExtensionEnabled(Constants.VK_EXT_EXTERNAL_MEMORY_DMA_BUF_EXTENSION_NAME)
                   && device.MainDevice.IsExtensionEnabled(Constants.VK_EXT_IMAGE_DRM_FORMAT_MODIFIER_EXTENSION_NAME);
        }

        if (!IsWindows || handleType is not (SharedHandleType.D3D11Texture or SharedHandleType.D3D12Resource)
            || !device.MainDevice.IsExtensionEnabled(Constants.VK_KHR_EXTERNAL_MEMORY_WIN32_EXTENSION_NAME))
        {
            return false;
        }

        var features = device.Adapter.GetExternalImageMemoryFeatures(format.VulkanFormat(),
            (ImageUsageFlagBits)ImportedTextureUsage, ToMemoryHandleType(handleType));
        return (features & ExternalMemoryFeatureFlagBits.ImportableBit) != 0;
    }

    /// <summary>Whether the timeline semaphores have <paramref name="feature"/> for handles of this type.</summary>
    internal static bool HasSemaphoreFeature(VulkanGraphicsDevice device, SharedHandleType handleType,
        ExternalSemaphoreFeatureFlagBits feature) =>
        (device.Adapter.GetTimelineSemaphoreFeatures(ToSemaphoreHandleType(handleType)) & feature) != 0;

    /// <summary>The Vulkan type of a semaphore shared through handles of <paramref name="type"/>.</summary>
    internal static ExternalSemaphoreHandleTypeFlagBits ToSemaphoreHandleType(SharedHandleType type) => IsFdHandle(type)
        ? ExternalSemaphoreHandleTypeFlagBits.OpaqueFdBit
        : ExternalSemaphoreHandleTypeFlagBits.OpaqueWin32Bit;

    public void Dispose()
    {
        foreach (var imported in _dmaBufs)
        {
            imported.Image.Dispose();
        }

        _dmaBufs.Clear();
        WaitForLastWrite();
        _writeStaging?.Dispose();
        _writeStaging = null;
        if (_kind != SharedSurfaceKind.Taken)
        {
            var logical = _device.LogicalDevice;
            if (_produceSemaphore != null) logical.DestroySemaphore(_produceSemaphore);
            if (_consumeSemaphore != null) logical.DestroySemaphore(_consumeSemaphore);
        }

        _produceSemaphore = null;
        _consumeSemaphore = null;
        if (_ownsHandles)
        {
            CloseSharedHandle(_memoryHandle);
            _memoryHandle = IntPtr.Zero;
            CloseSharedHandle(_produceHandle);
            _produceHandle = IntPtr.Zero;
            CloseSharedHandle(_consumeHandle);
            _consumeHandle = IntPtr.Zero;
        }
    }

    private ITextureImplementation CreateImportedImage(ITexture surface)
    {
        var memHandleType = ToMemoryHandleType(_imported.HandleType);
        var duplicate = -1;
        Func<VulkanImage, object> allocFactory = image => _useFd
            ? new ImportMemoryFdInfoKHR
            {
                HandleType = memHandleType,
                Fd = duplicate = DuplicateForImport(_imported.MemoryHandle),
                PNext = new MemoryDedicatedAllocateInfo { Image = image }
            }
            : new ImportMemoryWin32HandleInfoKHR
            {
                HandleType = memHandleType,
                Handle = (nuint)_imported.MemoryHandle,
                PNext = new MemoryDedicatedAllocateInfo { Image = image }
            };
        return VulkanTextureImplementation.CreateExternal(_device, surface,
            new ExternalMemoryImageCreateInfo { HandleTypes = memHandleType }, allocFactory, () =>
            {
                if (duplicate >= 0)
                {
                    PosixInterop.Close(duplicate);
                }
            }, uint.MaxValue);
    }

    private void OpenExported(SharedSurfaceDescriptor descriptor)
    {
        _ownsHandles = true;
        _surface.TransitionImageLayout(TextureLayout.ShaderRead);
        var memHandleType = ToMemoryHandleType(_handleType);
        _memoryHandle = ExportMemoryHandle(memHandleType);
        _device.LogicalDevice.GetImageMemoryRequirements(_surface.GetImage(), out var requirements);
        _produceHandle = CreateExportableSemaphore(out _produceSemaphore);
        _consumeHandle = CreateExportableSemaphore(out _consumeSemaphore);
        descriptor.HandleType = _handleType;
        descriptor.MemoryHandle = _memoryHandle;
        descriptor.AllocationSize = requirements.Size;
        descriptor.ProduceSemaphoreHandle = _produceHandle;
        descriptor.ConsumeSemaphoreHandle = _consumeHandle;
    }

    private static ulong Nv12Size(uint width, uint height) => (ulong)width * height * 3 / 2;

    private ImportedTexture ImportOrReuseDmaBuf(VulkanGraphicsDevice device, ReadOnlySpan<DmaBufPlane> planes,
        ulong modifier, uint width, uint height, out bool cached)
    {
        var buffer = planes.IsEmpty ? 0 : PosixInterop.InodeOf(planes[0].Fd);
        var key = planes.IsEmpty
            ? default
            : new DmaBufKey(buffer, modifier, width, height, planes.Length, planes[0].Offset, planes[0].Stride);
        for (var i = 0; i < _dmaBufs.Count; i++)
        {
            if (_dmaBufs[i].Key == key)
            {
                cached = true;
                return _dmaBufs[i].Image;
            }
        }

        var image = ImportDmaBuf(device, planes, modifier, width, height);
        cached = buffer != 0;
        if (cached)
        {
            if (_dmaBufs.Count == MaxImportedDmaBufs)
            {
                _dmaBufs[0].Image.Dispose();
                _dmaBufs.RemoveAt(0);
            }

            _dmaBufs.Add(new ImportedDmaBuf(key, image));
        }

        return image;
    }

    private ImageCopy[] ClampCopies(IReadOnlyList<Rectangle<int>> regions, uint width, uint height, out int count)
    {
        var planar = _surface.SurfaceFormat.PlaneCount > 1;
        var right = (int)Math.Min(width, _surface.Width);
        var bottom = (int)Math.Min(height, _surface.Height);
        if (planar)
        {
            right &= ~1;
            bottom &= ~1;
        }

        count = 0;
        var copies = new ImageCopy[planar ? regions.Count * 2 : regions.Count];
        foreach (var region in regions)
        {
            var x = Math.Clamp(region.X, 0, right);
            var y = Math.Clamp(region.Y, 0, bottom);
            var w = Math.Clamp(region.X + region.Width, x, right) - x;
            var h = Math.Clamp(region.Y + region.Height, y, bottom) - y;
            if (w <= 0 || h <= 0)
            {
                continue;
            }

            if (!planar)
            {
                copies[count++] = PlaneCopy(ImageAspectFlagBits.ColorBit, x, y, (uint)w, (uint)h);
                continue;
            }

            var (left, top) = (x & ~1, y & ~1);
            var (evenWidth, evenHeight) = ((uint)(Math.Min(x + w + 1, right) & ~1) - (uint)left,
                (uint)(Math.Min(y + h + 1, bottom) & ~1) - (uint)top);
            copies[count++] = PlaneCopy(ImageAspectFlagBits.Plane0Bit, left, top, evenWidth, evenHeight);
            copies[count++] = PlaneCopy(ImageAspectFlagBits.Plane1Bit, left / 2, top / 2, evenWidth / 2, evenHeight / 2);
        }

        return copies;
    }

    private static ImageCopy PlaneCopy(ImageAspectFlagBits plane, int x, int y, uint width, uint height) => new()
    {
        SrcOffset = new Offset3D { X = x, Y = y },
        DstOffset = new Offset3D { X = x, Y = y },
        Extent = new Extent3D { Width = width, Height = height, Depth = 1 },
        SrcSubresource = new ImageSubresourceLayers { AspectMask = plane, LayerCount = 1 },
        DstSubresource = new ImageSubresourceLayers { AspectMask = plane, LayerCount = 1 }
    };

    private void CopyFromImported(VulkanGraphicsDevice device, ITexture source, uint sourceFamily,
        ImageLayout sourceLayout,
        ImageCopy[] copies, int count, ulong frame, Semaphore drawn = null, bool giveBack = false)
    {
        var given = new SemaphoreWait(_consumeSemaphore, _lastWritten, PipelineStageFlagBits2.AllTransferBit);
        Submitted(device.SubmitAside(
            commandBuffer => RecordCopyFrom(device, commandBuffer, source, sourceFamily, sourceLayout, copies, count,
                giveBack),
            drawn == null ? [given] : [given, new SemaphoreWait(drawn, 0, PipelineStageFlagBits2.AllTransferBit)],
            [new SemaphoreSignal(_produceSemaphore, frame)]), frame);
        WaitForLastWrite();
    }

    private void Submitted(Result result, ulong frame)
    {
        if (result != Result.Success)
        {
            throw new InvalidOperationException($"Frame {frame} was not submitted: {result}.");
        }

        _lastWritten = frame;
    }

    private void CheckWritable(VulkanGraphicsDevice device, ulong frame)
    {
        if (_kind == SharedSurfaceKind.Taken)
        {
            throw new InvalidOperationException("A surface taken by a consumer is not written; its producer's is.");
        }

        if (!ReferenceEquals(device.MainDevice, _device.MainDevice))
        {
            throw new ArgumentException("The surface is on another main device.", nameof(device));
        }

        if (frame <= _lastWritten)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), $"Frame {frame} is not past {_lastWritten}, written before.");
        }

        if (ConsumeValue < _lastWritten)
        {
            throw new InvalidOperationException($"Frame {_lastWritten} written to this surface is not given back yet.");
        }
    }

    private TextureDescription DescribeImport(uint width, uint height)
    {
        var description = _surface.Description;
        description.Width = width;
        description.Height = height;
        description.Usage = ImportedTextureUsage;
        return description;
    }

    private ImportedTexture ImportTexture(VulkanGraphicsDevice device, IntPtr handle, SharedHandleType handleType,
        uint width, uint height)
    {
        // Without the extension Vulkan has no function to ask about the handle.
        if (handleType is not (SharedHandleType.D3D11Texture or SharedHandleType.D3D12Resource)
            || !device.MainDevice.IsExtensionEnabled(Constants.VK_KHR_EXTERNAL_MEMORY_WIN32_EXTENSION_NAME))
        {
            throw new NotSupportedException($"The device does not take a texture as {handleType}.");
        }

        var memHandleType = ToMemoryHandleType(handleType);
        var result = device.MainDevice.LogicalDevice.GetMemoryWin32HandlePropertiesKHR(memHandleType, (nuint)handle,
            out var handleProperties);
        if (result != Result.Success)
        {
            throw new NotSupportedException($"The device does not take the {handleType} handle: {result}.");
        }

        Func<VulkanImage, object> allocFactory = image => new ImportMemoryWin32HandleInfoKHR
        {
            HandleType = memHandleType,
            Handle = (nuint)handle,
            PNext = new MemoryDedicatedAllocateInfo { Image = image }
        };
        var imageInfo = new ExternalMemoryImageCreateInfo { HandleTypes = memHandleType };
        return new ImportedTexture(device, DescribeImport(width, height),
            texture => VulkanTextureImplementation.CreateExternal(device, texture, imageInfo, allocFactory, null,
                handleProperties.MemoryTypeBits), "SharedSurface(texture)");
    }

    private ImportedTexture ImportDmaBuf(VulkanGraphicsDevice device, ReadOnlySpan<DmaBufPlane> planes, ulong modifier,
        uint width, uint height)
    {
        if (planes.Length is 0 or > 4)
        {
            throw new NotSupportedException($"A DMA-BUF texture of {planes.Length} planes.");
        }

        var fd = planes[0].Fd;
        var buffer = planes.Length > 1 ? PosixInterop.InodeOf(fd) : 0;
        var layouts = new SubresourceLayout[planes.Length];
        for (var i = 0; i < planes.Length; i++)
        {
            if (i > 0 && planes[i].Fd != fd && (buffer == 0 || PosixInterop.InodeOf(planes[i].Fd) != buffer))
            {
                throw new NotSupportedException("A DMA-BUF texture whose planes are in more than one buffer.");
            }

            layouts[i] = new SubresourceLayout { Offset = planes[i].Offset, RowPitch = planes[i].Stride };
        }

        var format = _surface.Description.Format;
        if (!device.Adapter.ImportsDmaBuf(format.VulkanFormat(), (ImageUsageFlagBits)ImportedTextureUsage, modifier,
                planes.Length, width, height))
        {
            throw new NotSupportedException($"The device does not take a {width}×{height} {format} DMA-BUF of " +
                                            $"modifier 0x{modifier:X} in {planes.Length} planes.");
        }

        const ExternalMemoryHandleTypeFlagBits dmaBuf = ExternalMemoryHandleTypeFlagBits.DmaBufBitExt;
        var result = device.MainDevice.LogicalDevice.GetMemoryFdPropertiesKHR(dmaBuf, fd, out var fdProperties);
        if (result != Result.Success)
        {
            throw new NotSupportedException($"The device does not take the DMA-BUF: {result}.");
        }

        var description = DescribeImport(width, height);
        description.ImageTiling = TextureTiling.DrmFormatModifier;
        var imageInfo = new ExternalMemoryImageCreateInfo
        {
            HandleTypes = dmaBuf,
            PNext = new ImageDrmFormatModifierExplicitCreateInfoEXT
            {
                DrmFormatModifier = modifier,
                DrmFormatModifierPlaneCount = (uint)layouts.Length,
                PlaneLayouts = layouts
            }
        };

        var duplicate = -1;
        Func<VulkanImage, object> allocFactory = image => new ImportMemoryFdInfoKHR
        {
            HandleType = dmaBuf,
            Fd = duplicate = DuplicateForImport(fd),
            PNext = new MemoryDedicatedAllocateInfo { Image = image }
        };
        return new ImportedTexture(device, description,
            texture => VulkanTextureImplementation.CreateExternal(device, texture, imageInfo, allocFactory, () =>
            {
                if (duplicate >= 0)
                {
                    PosixInterop.Close(duplicate);
                }
            }, fdProperties.MemoryTypeBits), "SharedSurface(DMA-BUF)");
    }

    private void RecordCopyFrom(VulkanGraphicsDevice device, CommandBuffer commandBuffer, ITexture source,
        uint sourceFamily, ImageLayout sourceLayout, ImageCopy[] copies, int count, bool giveBack)
    {
        var family = device.MainDevice.QueueFamilyContainer.GetFamilyInfo(QueueFlagBits.GraphicsBit).FamilyIndex;
        commandBuffer.PipelineBarrier2(new DependencyInfo
        {
            ImageMemoryBarrierCount = 1,
            PImageMemoryBarriers = new[]
            {
                new ImageMemoryBarrier2
                {
                    SrcStageMask = PipelineStageFlagBits2.AllTransferBit,
                    DstStageMask = PipelineStageFlagBits2.AllTransferBit,
                    SrcAccessMask = AccessFlagBits2.None,
                    DstAccessMask = AccessFlagBits2.TransferReadBit,
                    OldLayout = sourceLayout,
                    NewLayout = ImageLayout.TransferSrcOptimal,
                    SrcQueueFamilyIndex = sourceFamily,
                    DstQueueFamilyIndex = family,
                    Image = source.GetImage(),
                    SubresourceRange = new ImageSubresourceRange
                    {
                        AspectMask = ImageAspectFlagBits.ColorBit,
                        LevelCount = 1,
                        LayerCount = 1
                    }
                }
            }
        });
        device.InsertImageMemoryBarrier(commandBuffer, _surface,
            AccessFlagBits2.None, AccessFlagBits2.TransferWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
        commandBuffer.CopyImage(source.GetImage(), ImageLayout.TransferSrcOptimal, _surface.GetImage(),
            ImageLayout.TransferDstOptimal, (uint)count, copies);
        device.InsertImageMemoryBarrier(commandBuffer, _surface,
            AccessFlagBits2.TransferWriteBit, AccessFlagBits2.None,
            ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
        if (!giveBack)
        {
            return;
        }

        commandBuffer.PipelineBarrier2(new DependencyInfo
        {
            ImageMemoryBarrierCount = 1,
            PImageMemoryBarriers = new[]
            {
                new ImageMemoryBarrier2
                {
                    SrcStageMask = PipelineStageFlagBits2.AllTransferBit,
                    DstStageMask = PipelineStageFlagBits2.None,
                    SrcAccessMask = AccessFlagBits2.None,
                    DstAccessMask = AccessFlagBits2.None,
                    OldLayout = ImageLayout.TransferSrcOptimal,
                    NewLayout = sourceLayout,
                    SrcQueueFamilyIndex = family,
                    DstQueueFamilyIndex = sourceFamily,
                    Image = source.GetImage(),
                    SubresourceRange = new ImageSubresourceRange
                    {
                        AspectMask = ImageAspectFlagBits.ColorBit,
                        LevelCount = 1,
                        LayerCount = 1
                    }
                }
            }
        });
    }

    private void RecordWrite(VulkanGraphicsDevice device, CommandBuffer commandBuffer, IBuffer staging,
        BufferImageCopy[] copies)
    {
        device.InsertImageMemoryBarrier(commandBuffer, _surface,
            AccessFlagBits2.None, AccessFlagBits2.TransferWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
        commandBuffer.CopyBufferToImage(staging.GetBuffer(), _surface.GetImage(), ImageLayout.TransferDstOptimal,
            (uint)copies.Length, copies);
        device.InsertImageMemoryBarrier(commandBuffer, _surface,
            AccessFlagBits2.TransferWriteBit, AccessFlagBits2.None,
            ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
    }

    private void WaitForLastWrite()
    {
        if (_lastWritten == 0 || _produceSemaphore == null || ProduceValue >= _lastWritten)
        {
            return;
        }

        var wait = new SemaphoreWaitInfo
        {
            SemaphoreCount = 1,
            PSemaphores = new[] { _produceSemaphore },
            PValues = new[] { _lastWritten }
        };
        _device.MainDevice.Observe(_device.LogicalDevice.WaitSemaphores(wait, ulong.MaxValue));
    }

    private void RecordCopy(VulkanGraphicsDevice device, CommandBuffer commandBuffer, ITexture copy)
    {
        device.InsertImageMemoryBarrier(commandBuffer, _surface,
            AccessFlagBits2.None, AccessFlagBits2.TransferReadBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferSrcOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
        device.InsertImageMemoryBarrier(commandBuffer, copy,
            AccessFlagBits2.ShaderReadBit, AccessFlagBits2.TransferWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.FragmentShaderBit, PipelineStageFlagBits2.AllTransferBit);

        var (width, height) = (_surface.Width, _surface.Height);
        ImageCopy[] regions = _surface.SurfaceFormat.PlaneCount > 1
            ?
            [
                PlaneCopy(ImageAspectFlagBits.Plane0Bit, 0, 0, width, height),
                PlaneCopy(ImageAspectFlagBits.Plane1Bit, 0, 0, width / 2, height / 2)
            ]
            : [PlaneCopy(ImageAspectFlagBits.ColorBit, 0, 0, width, height)];
        commandBuffer.CopyImage(_surface.GetImage(), ImageLayout.TransferSrcOptimal,
            copy.GetImage(), ImageLayout.TransferDstOptimal, (uint)regions.Length, regions);

        device.InsertImageMemoryBarrier(commandBuffer, _surface,
            AccessFlagBits2.TransferReadBit, AccessFlagBits2.None,
            ImageLayout.TransferSrcOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
        device.InsertImageMemoryBarrier(commandBuffer, copy,
            AccessFlagBits2.TransferWriteBit, AccessFlagBits2.ShaderReadBit,
            ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.FragmentShaderBit);
    }

    private ulong GetCounter(Semaphore semaphore)
    {
        if (semaphore == null) return 0;
        _device.LogicalDevice.GetSemaphoreCounterValue(semaphore, out var value);
        return value;
    }

    private void AcquireFromProducer()
    {
        var family = _device.MainDevice.QueueFamilyContainer.GetFamilyInfo(QueueFlagBits.GraphicsBit).FamilyIndex;
        var barrier = new ImageMemoryBarrier2
        {
            SrcStageMask = PipelineStageFlagBits2.TopOfPipeBit,
            DstStageMask = PipelineStageFlagBits2.AllTransferBit | PipelineStageFlagBits2.FragmentShaderBit,
            SrcAccessMask = AccessFlagBits2.None,
            DstAccessMask = AccessFlagBits2.TransferReadBit | AccessFlagBits2.ShaderReadBit,
            OldLayout = ImageLayout.ShaderReadOnlyOptimal,
            NewLayout = ImageLayout.ShaderReadOnlyOptimal,
            SrcQueueFamilyIndex = QueueFamilyExternal,
            DstQueueFamilyIndex = family,
            Image = _surface.GetImage(),
            SubresourceRange = new ImageSubresourceRange
            {
                AspectMask = ImageAspectFlagBits.ColorBit,
                LevelCount = 1,
                LayerCount = 1
            }
        };

        var commandBuffer = _device.BeginSingleTimeCommand();
        commandBuffer.PipelineBarrier2(new DependencyInfo
        {
            ImageMemoryBarrierCount = 1,
            PImageMemoryBarriers = new[] { barrier }
        });
        _device.EndSingleTimeCommand(commandBuffer);
        _surface.Layout = TextureLayout.ShaderRead;
    }

    private IntPtr ExportMemoryHandle(ExternalMemoryHandleTypeFlagBits memHandleType)
    {
        var logical = _device.LogicalDevice;
        Result res;
        if (!_useFd)
        {
            var getInfo = new MemoryGetWin32HandleInfoKHR
            {
                Memory = _surface.Vulkan.Memory,
                HandleType = memHandleType
            };
            res = logical.GetMemoryWin32HandleKHR(getInfo, out var handle);
            if (res != Result.Success) throw new Exception($"failed to export memory win32 handle: {res}");
            return (nint)handle;
        }

        var getFdInfo = new MemoryGetFdInfoKHR { Memory = _surface.Vulkan.Memory, HandleType = memHandleType };
        res = logical.GetMemoryFdKHR(getFdInfo, out var fd);
        if (res != Result.Success) throw new Exception($"failed to export memory fd: {res}");
        return (nint)fd;
    }

    private IntPtr CreateExportableSemaphore(out Semaphore semaphore)
    {
        var logical = _device.LogicalDevice;
        var semHandleType = _useFd
            ? ExternalSemaphoreHandleTypeFlagBits.OpaqueFdBit
            : ExternalSemaphoreHandleTypeFlagBits.OpaqueWin32Bit;

        var info = new SemaphoreCreateInfo
        {
            PNext = new ExportSemaphoreCreateInfo
            {
                HandleTypes = semHandleType,
                PNext = new SemaphoreTypeCreateInfo { SemaphoreType = SemaphoreType.Timeline, InitialValue = 0 }
            }
        };
        semaphore = logical.CreateSemaphore(info);

        Result res;
        if (!_useFd)
        {
            var getInfo = new SemaphoreGetWin32HandleInfoKHR { Semaphore = semaphore, HandleType = semHandleType };
            res = logical.GetSemaphoreWin32HandleKHR(getInfo, out var handle);
            if (res != Result.Success) throw new Exception($"failed to export semaphore win32 handle: {res}");
            return (nint)handle;
        }

        var getFdInfo = new SemaphoreGetFdInfoKHR { Semaphore = semaphore, HandleType = semHandleType };
        res = logical.GetSemaphoreFdKHR(getFdInfo, out var fd);
        if (res != Result.Success) throw new Exception($"failed to export semaphore fd: {res}");
        return (nint)fd;
    }

    private Semaphore ImportSemaphore(IntPtr handle)
    {
        var logical = _device.LogicalDevice;
        var semaphore = logical.CreateSemaphore(new SemaphoreCreateInfo
        {
            PNext = new SemaphoreTypeCreateInfo { SemaphoreType = SemaphoreType.Timeline, InitialValue = 0 }
        });
        Result res;
        if (!_useFd)
        {
            res = logical.ImportSemaphoreWin32HandleKHR(new ImportSemaphoreWin32HandleInfoKHR
            {
                Semaphore = semaphore,
                HandleType = ExternalSemaphoreHandleTypeFlagBits.OpaqueWin32Bit,
                Handle = (nuint)handle
            });
        }
        else
        {
            var fd = DuplicateForImport(handle);
            res = logical.ImportSemaphoreFdKHR(new ImportSemaphoreFdInfoKHR
            {
                Semaphore = semaphore,
                HandleType = ExternalSemaphoreHandleTypeFlagBits.OpaqueFdBit,
                Fd = fd
            });
            if (res != Result.Success) PosixInterop.Close(fd);
        }

        if (res != Result.Success)
        {
            logical.DestroySemaphore(semaphore);
            throw new Exception($"failed to import semaphore handle: {res}");
        }

        return semaphore;
    }

    private static bool IsFdHandle(SharedHandleType type) => type == SharedHandleType.OpaqueFd;

    private static ExternalMemoryHandleTypeFlagBits ToMemoryHandleType(SharedHandleType type) => type switch
    {
        SharedHandleType.OpaqueWin32 => ExternalMemoryHandleTypeFlagBits.OpaqueWin32Bit,
        SharedHandleType.OpaqueFd => ExternalMemoryHandleTypeFlagBits.OpaqueFdBit,
        SharedHandleType.D3D11Texture => ExternalMemoryHandleTypeFlagBits.D3d11TextureBit,
        SharedHandleType.D3D12Resource => ExternalMemoryHandleTypeFlagBits.D3d12ResourceBit,
        SharedHandleType.DmaBuf => ExternalMemoryHandleTypeFlagBits.DmaBufBitExt,
        _ => ExternalMemoryHandleTypeFlagBits.OpaqueWin32Bit
    };

    private static int DuplicateForImport(IntPtr handle)
    {
        var fd = PosixInterop.Dup((int)handle);
        if (fd < 0)
        {
            throw new Exception($"failed to duplicate the shared descriptor {handle} for import: errno " +
                                $"{Marshal.GetLastPInvokeError()}");
        }

        return fd;
    }

    private void CloseSharedHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        if (_useFd) PosixInterop.Close((int)handle);
        else Win32Interop.CloseHandle(handle);
    }
}
