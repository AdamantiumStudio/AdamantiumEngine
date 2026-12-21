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

/// <summary>A GPU surface shared across processes and APIs through an OS handle:
/// <see cref="CreateExportable(IGraphicsDevice, uint, uint, SurfaceFormat, SharedHandleType?, string, uint)"/> exports one,
/// <see cref="Import"/> binds a producer's zero-copy. Within one logical device
/// <see cref="CreateInDevice(IGraphicsDevice, uint, uint, SurfaceFormat, string, uint)"/> shares it
/// as it is, with no handle. Owners dispose it explicitly.</summary>
public sealed unsafe class SharedSurface : Texture
{
    private static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    private Semaphore _produceSemaphore;
    private Semaphore _consumeSemaphore;

    private bool _ownsSemaphores = true;
    private bool _ownsHandles;

    // A surface of its own device's consumer (CreateInDevice) is used by its takers as it is: the producer frees it once
    // it is disposed and the last of them let go - not while one still reads its timelines or copies its image.
    private readonly object _shareLock = new();
    private int _takers;
    private bool _gone;
    private bool _freeWhenLetGo;
    private SharedSurface _producer;
    private bool _useFd;
    private IntPtr _memoryHandle;
    private IntPtr _produceHandle;
    private IntPtr _consumeHandle;
    private ulong _latched;
    private ulong _consumeSignaled;
    private Texture _copy;
    private const ulong MaxWriteBytes = int.MaxValue;
    private const TextureUsage ImportedTextureUsage = TextureUsage.CopySource | TextureUsage.Sampled;
    private Buffer _writeStaging;
    private ulong _lastWritten;
    private SharedSurface[] _others = [];
    private HostFrameImport _hostFrames;
    private const int KeptDmaBufs = 4;
    private const uint QueueFamilyExternal = ~1u;
    private const uint QueueFamilyForeign = ~2u;
    private readonly List<KeptDmaBuf> _dmaBufs = [];

    public SharedSurfaceDescriptor Descriptor { get; private set; }

    /// <summary>Producer→consumer semaphore (frame ready). Wait on this before sampling the surface.</summary>
    public Semaphore ProduceSemaphore => _produceSemaphore;

    /// <summary>Consumer→producer semaphore (sampling done). Signal this after sampling so the producer can reuse.</summary>
    public Semaphore ConsumeSemaphore => _consumeSemaphore;

    /// <summary>Current value of the produce timeline (last frame the producer finished writing).</summary>
    public ulong ProduceValue => GetCounter(_produceSemaphore);

    /// <summary>Current value of the consume timeline (last frame the consumer finished latching).</summary>
    public ulong ConsumeValue => GetCounter(_consumeSemaphore);

    /// <summary>How many surfaces the producer rotates through: this one and <see cref="SurfaceAt"/> the others.</summary>
    public int BufferCount => 1 + _others.Length;

    /// <summary>One of the surfaces the producer rotates through; 0 is this one. Each has its own produce and consume
    /// timelines, numbered by the frames written to it.</summary>
    public SharedSurface SurfaceAt(int index) => index == 0 ? this : _others[index - 1];

    /// <summary>
    /// For the consumer: the newest frame the producer has finished in any of its surfaces, handed out once - 0 when
    /// nothing is new since the last call, whoever made it.
    /// </summary>
    public ulong LatchNewFrame() => LatchNewest(out _);

    /// <summary>For the consumer: a frame newer than the last one latched has been submitted by a producer in the same
    /// process and has not been latched yet - it may still be drawing.</summary>
    public bool AwaitsFrame => Descriptor != null && Descriptor.Submitted > _latched;

    private ulong LatchNewest(out SharedSurface source)
    {
        source = null;
        var newest = 0ul;
        for (var i = 0; i < BufferCount; i++)
        {
            var surface = SurfaceAt(i);
            var produced = surface.ProduceValue;
            if (produced > newest)
            {
                newest = produced;
                source = surface;
            }
        }

        if (newest <= _latched)
        {
            source = null;
            return 0;
        }

        _latched = newest;
        return newest;
    }

    /// <summary>For the producer: waits until the consumer has finished with frame <paramref name="value"/>, up to
    /// <paramref name="timeout"/>. False when it ran out first.</summary>
    public bool WaitConsumed(ulong value, TimeSpan timeout)
    {
        if (_consumeSemaphore == null || value == 0) return true;

        var wait = new SemaphoreWaitInfo
        {
            SemaphoreCount = 1,
            PSemaphores = new[] { _consumeSemaphore },
            PValues = new[] { value }
        };
        return GraphicsDevice.LogicalDevice.WaitSemaphores(wait, (ulong)timeout.Ticks * 100) == Result.Success;
    }

    /// <summary>The consumer's copy of the last frame latched by <see cref="LatchCopy"/>, sampled in place of the surface
    /// so the producer may write its next frame meanwhile; <c>null</c> before the first latch.</summary>
    public ITexture LatchedCopy => _hostFrames == null ? _copy : _latched > 0 ? this : null;

    /// <summary>
    /// For the consumer, outside a render pass: when the producer has finished a frame newer than <see cref="LatchedCopy"/>
    /// in any of its surfaces, copies the newest into that texture on <paramref name="device"/>, submitted on its own ahead
    /// of the frame. The copy waits for the frame on its surface's produce timeline; once it is done every surface is given
    /// back on its consume timeline - the one copied, and the others holding older frames nobody will read - so the
    /// producer writes again right after it, not once the consumer's whole frame has run. One import per surface: a second
    /// one would copy a frame the first released to the producer. Each call asks for the next frame through
    /// <see cref="SharedSurfaceDescriptor.Demand"/>.
    /// </summary>
    public void LatchCopy(IGraphicsDevice device)
    {
        Descriptor?.Demand.Raise();
        if (_hostFrames != null)
        {
            _latched = Math.Max(_latched, _hostFrames.LatchInto(device, this));
            return;
        }

        var frame = LatchNewest(out var source);
        if (frame == 0)
        {
            return;
        }

        _copy ??= New(device, BuildDescription(Width, Height, Description.Format, YCbCrConversion), "SharedSurface(copy)");

        var released = new List<SemaphoreSignal>(BufferCount);
        for (var i = 0; i < BufferCount; i++)
        {
            var surface = SurfaceAt(i);
            var produced = ReferenceEquals(surface, source) ? frame : surface.ProduceValue;
            var through = produced <= frame ? produced : 0;
            if (through > surface._consumeSignaled && surface._consumeSemaphore != null)
            {
                surface._consumeSignaled = through;
                released.Add(new SemaphoreSignal(surface._consumeSemaphore, through));
            }
        }

        var copy = _copy;
        device.SubmitAside(commandBuffer => source.RecordCopy(device, commandBuffer, copy),
            source._produceSemaphore, PipelineStageFlagBits2.AllTransferBit, frame, released);
    }

    /// <summary>
    /// For a producer whose frames are on the CPU: writes <paramref name="regions"/> into this surface as frame
    /// <paramref name="frame"/> of its produce timeline, submitted on its own on <paramref name="device"/>; the pixels are
    /// copied before the call returns. Only the producer's own surface is written, and only once the consumer has given
    /// it back from the frame written to it before - test <see cref="ConsumeValue"/> first, as a producer picks a free
    /// surface of its ring. Called on the thread that owns <paramref name="device"/>: a device of the producer's own on
    /// the surface's main device, not the consumer's, whose render thread submits on it meanwhile. The rest is the
    /// producer's, as for a frame drawn on the GPU: in a ring, the regions that changed since this surface was last
    /// written - the frames written to the others meanwhile included; and <see cref="SharedSurfaceDescriptor.NoteSubmitted"/>
    /// on the ring's descriptor - only for a frame written: false when there was nothing to write.
    /// </summary>
    public bool WriteRegions(IGraphicsDevice device, IReadOnlyList<TextureRegionUpdate> regions, ulong frame)
    {
        CheckWritable(device, frame);
        if (regions.Count == 0)
        {
            return false;
        }

        var pixelSize = SurfaceFormat.SizeInBytes;
        var planar = SurfaceFormat.PlaneCount > 1;
        ulong total = 0;
        foreach (var region in regions)
        {
            VulkanGraphicsDevice.CheckRegion(this, region, pixelSize, inPlanes: true);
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
            var whole = planar ? Nv12Size(Width, Height) : (ulong)Width * Height * (ulong)pixelSize;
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

    /// <summary>Whether <paramref name="device"/> imports a texture of another API on its adapter, shared through a
    /// handle of <paramref name="handleType"/>, in <paramref name="format"/> - what the <c>CopyFrom</c> methods take.</summary>
    public static bool CanCopyFrom(IGraphicsDevice device, SharedHandleType handleType, SurfaceFormat format)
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

        var features = device.Adapter.GetExternalImageMemoryFeatures(format.VulkanFormat(), (ImageUsageFlagBits)ImportedTextureUsage,
            ToMemoryHandleType(handleType));
        return (features & ExternalMemoryFeatureFlagBits.ImportableBit) != 0;
    }

    /// <summary>Whether <paramref name="device"/> imports a texture shared as a DMA-BUF in <paramref name="format"/>,
    /// <paramref name="width"/> × <paramref name="height"/>, laid out as DRM format modifier <paramref name="modifier"/>
    /// says in <paramref name="planeCount"/> planes - what
    /// <see cref="CopyFrom(IGraphicsDevice, ReadOnlySpan{DmaBufPlane}, ulong, uint, uint, IReadOnlyList{Rectangle{int}}, ulong)"/>
    /// takes. For a producer that chooses the layout of its frames before the first: a modifier the device does not
    /// take would be refused at every copy.</summary>
    public static bool CanCopyFrom(IGraphicsDevice device, SurfaceFormat format, ulong modifier, int planeCount,
        uint width, uint height) =>
        CanCopyFrom(device, SharedHandleType.DmaBuf, format)
        && device.Adapter.ImportsDmaBuf(format.VulkanFormat(), (ImageUsageFlagBits)ImportedTextureUsage, modifier, planeCount, width,
            height);

    /// <summary>
    /// For a producer whose frames are textures of another API on the same adapter - a D3D11 texture by its NT handle:
    /// copies <paramref name="regions"/> of the texture behind <paramref name="handle"/>, <paramref name="width"/> ×
    /// <paramref name="height"/> pixels in this surface's format and drawn to the end, into this surface as frame
    /// <paramref name="frame"/>, and returns once the copy is done - the texture is its producer's again. Test
    /// <see cref="CanCopyFrom(IGraphicsDevice, SharedHandleType, SurfaceFormat)"/> first; a handle the device does not
    /// take throws <see cref="NotSupportedException"/>.
    /// Otherwise as <see cref="WriteRegions"/>: false when no region lies in both the texture and this surface.
    /// </summary>
    public bool CopyFrom(IGraphicsDevice device, IntPtr handle, SharedHandleType handleType, uint width, uint height,
        IReadOnlyList<Rectangle<int>> regions, ulong frame)
    {
        CheckWritable(device, frame);
        var copies = ClampCopies(regions, width, height, out var count);
        if (count == 0)
        {
            return false;
        }

        using var source = ImportTexture(device, handle, handleType, width, height, Description.Format, YCbCrConversion);
        CopyFromImported(device, source, QueueFamilyExternal, ImageLayout.Undefined, copies, count, frame);
        return true;
    }

    /// <summary>
    /// For a producer on Linux whose frames are textures of another API on the same adapter, shared as a DMA-BUF: as
    /// <see cref="CopyFrom(IGraphicsDevice, IntPtr, SharedHandleType, uint, uint, IReadOnlyList{Rectangle{int}}, ulong)"/>,
    /// the texture given by its <paramref name="planes"/>, laid out as DRM format modifier <paramref name="modifier"/>
    /// says. Test <see cref="CanCopyFrom(IGraphicsDevice, SharedHandleType, SurfaceFormat)"/> with
    /// <see cref="SharedHandleType.DmaBuf"/> first - and the layout by
    /// <see cref="CanCopyFrom(IGraphicsDevice, SurfaceFormat, ulong, int, uint, uint)"/> -; a texture the device does
    /// not take - its modifier, or planes in more than one buffer - throws <see cref="NotSupportedException"/>. The
    /// descriptors stay the producer's.
    /// </summary>
    public bool CopyFrom(IGraphicsDevice device, ReadOnlySpan<DmaBufPlane> planes, ulong modifier, uint width, uint height,
        IReadOnlyList<Rectangle<int>> regions, ulong frame)
    {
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

    /// <summary>How many DMA-BUFs this surface keeps imported for the frames that come in them again. A producer hands
    /// over its frames in a few buffers it draws into in turn: each imported once and kept, by the buffer and its layout
    /// (<see cref="DmaBufKey"/>). As many as a ring a producer draws in may hold; the oldest goes when another comes - a
    /// buffer the producer has let go of, or the ones of a size it drew at before.</summary>
    internal int KeptDmaBufCount => _dmaBufs.Count;

    private SharedSurface ImportOrReuseDmaBuf(IGraphicsDevice device, ReadOnlySpan<DmaBufPlane> planes, ulong modifier,
        uint width, uint height, out bool cached)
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

        var image = ImportDmaBuf(device, planes, modifier, width, height, Description.Format, YCbCrConversion);
        cached = buffer != 0;
        if (cached)
        {
            if (_dmaBufs.Count == KeptDmaBufs)
            {
                _dmaBufs[0].Image.Dispose();
                _dmaBufs.RemoveAt(0);
            }

            _dmaBufs.Add(new KeptDmaBuf(key, image));
        }

        return image;
    }

    /// <summary>The writes still pending on the buffer - its producer's drawing of the frame - as a semaphore the copy
    /// waits for: a driver that does not wait on a DMA-BUF's writes by itself (implicit sync is the kernel driver's, and
    /// not every one's) would copy a frame half drawn. Null where the kernel or the device cannot say; the copy then
    /// relies on implicit sync. Imported, the sync file is the semaphore's; refused, it is closed.</summary>
    internal static Semaphore ImportPendingWrites(IGraphicsDevice device, int fd)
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

    // Of NV12, each region widened to even edges - its color is one to 2 by 2 pixels - and copied plane by plane.
    private ImageCopy[] ClampCopies(IReadOnlyList<Rectangle<int>> regions, uint width, uint height, out int count)
    {
        var planar = SurfaceFormat.PlaneCount > 1;
        var right = (int)Math.Min(width, Width);
        var bottom = (int)Math.Min(height, Height);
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

    // The copy of a rectangle of one plane - or of a texture's color - to the same place of another texture.
    private static ImageCopy PlaneCopy(ImageAspectFlagBits plane, int x, int y, uint width, uint height) => new()
    {
        SrcOffset = new Offset3D { X = x, Y = y },
        DstOffset = new Offset3D { X = x, Y = y },
        Extent = new Extent3D { Width = width, Height = height, Depth = 1 },
        SrcSubresource = new ImageSubresourceLayers { AspectMask = plane, LayerCount = 1 },
        DstSubresource = new ImageSubresourceLayers { AspectMask = plane, LayerCount = 1 }
    };

    private void CopyFromImported(IGraphicsDevice device, SharedSurface source, uint sourceFamily, ImageLayout sourceLayout,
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

    private void CheckWritable(IGraphicsDevice device, ulong frame)
    {
        if (_producer != null)
        {
            throw new InvalidOperationException("A surface taken by a consumer is not written; its producer's is.");
        }

        if (!ReferenceEquals(device.MainDevice, GraphicsDevice.MainDevice))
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

    private static SharedSurface ImportTexture(IGraphicsDevice device, IntPtr handle, SharedHandleType handleType,
        uint width, uint height, SurfaceFormat format, YCbCrConversion conversion)
    {
        var memHandleType = ToMemoryHandleType(handleType);
        var result = device.MainDevice.LogicalDevice.GetMemoryWin32HandlePropertiesKHR(memHandleType, (nuint)handle,
            out var handleProperties);
        if (result != Result.Success)
        {
            throw new NotSupportedException($"The device does not take the {handleType} handle: {result}.");
        }

        var description = BuildDescription(width, height, format, conversion);
        description.Usage = ImportedTextureUsage;
        Func<VulkanImage, object> allocFactory = image => new ImportMemoryWin32HandleInfoKHR
        {
            HandleType = memHandleType,
            Handle = (nuint)handle,
            PNext = new MemoryDedicatedAllocateInfo { Image = image }
        };
        var surface = new SharedSurface(device, description, new ExternalMemoryImageCreateInfo { HandleTypes = memHandleType },
            allocFactory, "SharedSurface(texture)", memoryTypeBits: handleProperties.MemoryTypeBits);
        surface._ownsHandles = false;
        return surface;
    }

    private static SharedSurface ImportDmaBuf(IGraphicsDevice device, ReadOnlySpan<DmaBufPlane> planes, ulong modifier,
        uint width, uint height, SurfaceFormat format, YCbCrConversion conversion)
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

        if (!device.Adapter.ImportsDmaBuf(format.VulkanFormat(), (ImageUsageFlagBits)ImportedTextureUsage, modifier, planes.Length,
                width, height))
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

        var description = BuildDescription(width, height, format, conversion);
        description.Usage = ImportedTextureUsage;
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
        var surface = new SharedSurface(device, description, imageInfo, allocFactory, "SharedSurface(DMA-BUF)", () =>
        {
            if (duplicate >= 0)
            {
                PosixInterop.Close(duplicate);
            }
        }, fdProperties.MemoryTypeBits);
        surface._ownsHandles = false;
        return surface;
    }

    private void RecordCopyFrom(IGraphicsDevice device, CommandBuffer commandBuffer, SharedSurface source,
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
        device.InsertImageMemoryBarrier(commandBuffer, this,
            AccessFlagBits2.None, AccessFlagBits2.TransferWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
        commandBuffer.CopyImage(source.GetImage(), ImageLayout.TransferSrcOptimal, this.GetImage(),
            ImageLayout.TransferDstOptimal, (uint)count, copies);
        device.InsertImageMemoryBarrier(commandBuffer, this,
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

    private void RecordWrite(IGraphicsDevice device, CommandBuffer commandBuffer, Buffer staging, BufferImageCopy[] copies)
    {
        device.InsertImageMemoryBarrier(commandBuffer, this,
            AccessFlagBits2.None, AccessFlagBits2.TransferWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
        commandBuffer.CopyBufferToImage(staging.GetBuffer(), this.GetImage(), ImageLayout.TransferDstOptimal, (uint)copies.Length,
            copies);
        device.InsertImageMemoryBarrier(commandBuffer, this,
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
        GraphicsDevice.MainDevice.Observe(GraphicsDevice.LogicalDevice.WaitSemaphores(wait, ulong.MaxValue));
    }

    private void RecordCopy(IGraphicsDevice device, CommandBuffer commandBuffer, ITexture copy)
    {
        device.InsertImageMemoryBarrier(commandBuffer, this,
            AccessFlagBits2.None, AccessFlagBits2.TransferReadBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferSrcOptimal,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllTransferBit);
        device.InsertImageMemoryBarrier(commandBuffer, copy,
            AccessFlagBits2.ShaderReadBit, AccessFlagBits2.TransferWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.FragmentShaderBit, PipelineStageFlagBits2.AllTransferBit);

        ImageCopy[] regions = SurfaceFormat.PlaneCount > 1
            ?
            [
                PlaneCopy(ImageAspectFlagBits.Plane0Bit, 0, 0, Width, Height),
                PlaneCopy(ImageAspectFlagBits.Plane1Bit, 0, 0, Width / 2, Height / 2)
            ]
            : [PlaneCopy(ImageAspectFlagBits.ColorBit, 0, 0, Width, Height)];
        commandBuffer.CopyImage(this.GetImage(), ImageLayout.TransferSrcOptimal,
            copy.GetImage(), ImageLayout.TransferDstOptimal, (uint)regions.Length, regions);

        device.InsertImageMemoryBarrier(commandBuffer, this,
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
        GraphicsDevice.LogicalDevice.GetSemaphoreCounterValue(semaphore, out var value);
        return value;
    }

    private SharedSurface(IGraphicsDevice device, TextureDescription description, object imagePNext,
        Func<VulkanImage, object> allocPNextFactory, string name, Action allocationRefused = null,
        uint memoryTypeBits = uint.MaxValue)
        : base(device, description, texture => VulkanTextureImplementation.CreateExternal(texture, imagePNext,
            allocPNextFactory, allocationRefused, memoryTypeBits), name)
    {
    }

    // The consumer's side of a surface of its own logical device: the producer's image and timelines, owned by it, held
    // for it already (Take). Named as the producer's: a debug name set here would rename the producer's image.
    private SharedSurface(IGraphicsDevice device, SharedSurface producer)
        : base(device,
            BuildDescription(producer.Width, producer.Height, producer.Description.Format, producer.YCbCrConversion),
            TextureUsage.Sampled, texture => VulkanTextureImplementation.Borrow(texture, producer.GetImage(), false),
            producer.Name)
    {
        _produceSemaphore = producer._produceSemaphore;
        _consumeSemaphore = producer._consumeSemaphore;
        _ownsSemaphores = false;
        Descriptor = producer.Descriptor;
        _producer = producer;
    }

    // Holds producer for a taker made of it - refused once it is disposed, checked under the lock its Dispose takes.
    private static SharedSurface Take(IGraphicsDevice device, SharedSurface producer)
    {
        lock (producer._shareLock)
        {
            if (producer._gone)
            {
                throw new NotSupportedException("The surface is disposed; it is not taken again.");
            }

            producer._takers++;
        }

        try
        {
            return new SharedSurface(device, producer);
        }
        catch
        {
            producer.LetGo();
            throw;
        }
    }

    private void LetGo()
    {
        bool free;
        lock (_shareLock)
        {
            _takers--;
            free = _takers == 0 && _freeWhenLetGo;
        }

        if (free)
        {
            Free(true);
        }
    }

    /// <summary>
    /// Allocates an exportable surface: a dedicated image whose memory and semaphores can be shared with another
    /// process/API. The returned <see cref="Descriptor"/> carries the OS handles to hand off to the consumer.
    /// <paramref name="handleType"/> defaults to the platform's opaque type (Win32 handle / POSIX fd). With
    /// <paramref name="bufferCount"/> above one the producer rotates through that many surfaces, writing one while the
    /// consumer copies another (see <see cref="SurfaceAt"/>); the descriptor carries the others in
    /// <see cref="SharedSurfaceDescriptor.Others"/>.
    /// </summary>
    public static SharedSurface CreateExportable(IGraphicsDevice device, uint width, uint height, SurfaceFormat format,
        SharedHandleType? handleType = null, string name = "SharedSurface(export)", uint bufferCount = 1) =>
        CreateRing(bufferCount,
            () => CreateExportableSingle(device, width, height, format, NoConversion(format), handleType, name));

    /// <summary>As <see cref="CreateExportable(IGraphicsDevice, uint, uint, SurfaceFormat, SharedHandleType?, string, uint)"/>,
    /// a surface of Y'CbCr - NV12 - in <paramref name="conversion"/>'s format, sampled as RGB through it; the descriptor
    /// carries its matrix and range.</summary>
    public static SharedSurface CreateExportable(IGraphicsDevice device, uint width, uint height,
        YCbCrConversion conversion, SharedHandleType? handleType = null, string name = "SharedSurface(export)",
        uint bufferCount = 1)
    {
        ArgumentNullException.ThrowIfNull(conversion);
        return CreateRing(bufferCount,
            () => CreateExportableSingle(device, width, height, conversion.Format, conversion, handleType, name));
    }

    /// <summary>A surface for a consumer on the same logical device as <paramref name="device"/>: as
    /// <see cref="CreateExportable(IGraphicsDevice, uint, uint, SurfaceFormat, SharedHandleType?, string, uint)"/>, but
    /// its image and timeline semaphores are plain ones, used by the consumer as
    /// they are - no OS handle, so a device that exports none shares it as well, and nothing goes through the system.
    /// Its <see cref="Descriptor"/> carries the surface in <see cref="SharedSurfaceDescriptor.DeviceSurface"/>.</summary>
    public static SharedSurface CreateInDevice(IGraphicsDevice device, uint width, uint height, SurfaceFormat format,
        string name = "SharedSurface(device)", uint bufferCount = 1) =>
        CreateRing(bufferCount, () => CreateInDeviceSingle(device, width, height, format, NoConversion(format), name));

    /// <summary>As <see cref="CreateInDevice(IGraphicsDevice, uint, uint, SurfaceFormat, string, uint)"/>, a surface of
    /// Y'CbCr - NV12 - in <paramref name="conversion"/>'s format, sampled as RGB through it: video frames as decoders
    /// give them. Its pixels are written Y' rows then CbCr rows (<see cref="WriteRegions"/>), its regions of even edges.
    /// </summary>
    public static SharedSurface CreateInDevice(IGraphicsDevice device, uint width, uint height,
        YCbCrConversion conversion, string name = "SharedSurface(device)", uint bufferCount = 1)
    {
        ArgumentNullException.ThrowIfNull(conversion);
        return CreateRing(bufferCount,
            () => CreateInDeviceSingle(device, width, height, conversion.Format, conversion, name));
    }

    // A format of planes is sampled only through its conversion: made by the overloads that take one.
    private static YCbCrConversion NoConversion(SurfaceFormat format) => format.PlaneCount > 1
        ? throw new ArgumentException(
            $"A surface of {format} is sampled through a Y'CbCr conversion; make it with one.", nameof(format))
        : null;

    // The first surface of the ring made by createSingle, holding the others; its descriptor names theirs.
    private static SharedSurface CreateRing(uint bufferCount, Func<SharedSurface> createSingle)
    {
        var surface = createSingle();
        if (bufferCount <= 1) return surface;

        surface._others = new SharedSurface[bufferCount - 1];
        var others = new SharedSurfaceDescriptor[bufferCount - 1];
        try
        {
            for (var i = 0; i < others.Length; i++)
            {
                surface._others[i] = createSingle();
                others[i] = surface._others[i].Descriptor;
            }
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        surface.Descriptor.Others = others;
        surface.Descriptor.BufferCount = bufferCount;
        return surface;
    }

    private static SharedSurface CreateInDeviceSingle(IGraphicsDevice device, uint width, uint height, SurfaceFormat format,
        YCbCrConversion conversion, string name)
    {
        var description = BuildDescription(width, height, format, conversion);
        var surface = new SharedSurface(device, description, null, null, name);
        try
        {
            surface.TransitionImageLayout(description.DesiredImageLayout);
            surface._produceSemaphore = surface.GraphicsDevice.CreateTimelineSemaphore();
            surface._consumeSemaphore = surface.GraphicsDevice.CreateTimelineSemaphore();
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        surface.Descriptor = new SharedSurfaceDescriptor
        {
            Width = width,
            Height = height,
            Format = format,
            BufferCount = 1,
            DeviceSurface = surface
        };
        surface.Describe(conversion);
        return surface;
    }

    /// <summary>Whether the device exports the timeline semaphores a surface shared through handles of this type
    /// signals its frames with - the platform's opaque type when none is given. The memory is checked as it is made.
    /// </summary>
    public static bool CanExport(IGraphicsDevice device, SharedHandleType? handleType = null) =>
        HasSemaphoreFeature(device, handleType ?? DefaultHandleType, ExternalSemaphoreFeatureFlagBits.ExportableBit);

    /// <summary>Whether the device imports the timeline semaphores of a surface shared through handles of this type -
    /// the platform's opaque type when none is given. The memory is checked as it is imported.</summary>
    public static bool CanImport(IGraphicsDevice device, SharedHandleType? handleType = null) =>
        handleType == SharedHandleType.HostMemory || HasSemaphoreFeature(device, handleType ?? DefaultHandleType, ExternalSemaphoreFeatureFlagBits.ImportableBit);

    private static bool HasSemaphoreFeature(IGraphicsDevice device, SharedHandleType handleType,
        ExternalSemaphoreFeatureFlagBits feature) =>
        (device.Adapter.GetTimelineSemaphoreFeatures(ToSemaphoreHandleType(handleType)) & feature) != 0;

    // The descriptor carries the surface's conversion, as a consumer imports it by.
    private void Describe(YCbCrConversion conversion)
    {
        if (conversion != null)
        {
            Descriptor.YCbCrMatrix = conversion.Matrix;
            Descriptor.YCbCrRange = conversion.Range;
        }
    }

    private static SharedSurface CreateExportableSingle(IGraphicsDevice device, uint width, uint height, SurfaceFormat format,
        YCbCrConversion conversion, SharedHandleType? handleType, string name)
    {
        var resolvedType = handleType ?? DefaultHandleType;
        if (!CanExport(device, resolvedType))
        {
            throw new NotSupportedException($"{device.Adapter.AdapterProperties.DeviceName} cannot export timeline " +
                                            $"semaphores as {ToSemaphoreHandleType(resolvedType)} handles, so it " +
                                            "cannot share a surface through them.");
        }

        var memHandleType = ToMemoryHandleType(resolvedType);
        var description = BuildDescription(width, height, format, conversion);

        var externalInfo = new ExternalMemoryImageCreateInfo { HandleTypes = memHandleType };
        Func<VulkanImage, object> allocFactory = image => new ExportMemoryAllocateInfo
        {
            HandleTypes = memHandleType,
            PNext = new MemoryDedicatedAllocateInfo { Image = image }
        };

        var surface = new SharedSurface(device, description, externalInfo, allocFactory, name);
        surface._useFd = IsFdHandle(resolvedType);
        surface._ownsHandles = true;
        MemoryRequirements req;
        try
        {
            surface.TransitionImageLayout(description.DesiredImageLayout);

            var logical = surface.GraphicsDevice.LogicalDevice;
            surface._memoryHandle = surface.ExportMemoryHandle(memHandleType);
            logical.GetImageMemoryRequirements(surface.GetImage(), out req);

            surface._produceHandle = surface.CreateExportableSemaphore(out surface._produceSemaphore);
            surface._consumeHandle = surface.CreateExportableSemaphore(out surface._consumeSemaphore);
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        surface.Descriptor = new SharedSurfaceDescriptor
        {
            HandleType = resolvedType,
            MemoryHandle = surface._memoryHandle,
            AllocationSize = req.Size,
            Width = width,
            Height = height,
            Format = format,
            ProduceSemaphoreHandle = surface._produceHandle,
            ConsumeSemaphoreHandle = surface._consumeHandle,
            BufferCount = 1
        };
        surface.Describe(conversion);
        return surface;
    }

    /// <summary>
    /// Imports an externally produced surface zero-copy: allocates a local image bound to the producer's shared
    /// memory and imports its produce/consume semaphores. The image samples the producer's frames directly. A surface of
    /// <paramref name="device"/>'s own logical device
    /// (<see cref="CreateInDevice(IGraphicsDevice, uint, uint, SurfaceFormat, string, uint)"/>) is taken as it is - its image and
    /// timelines, still the producer's; one of another device cannot be. A ring in memory of the process
    /// (<see cref="SharedHandleType.HostMemory"/>) has each newest frame copied into this surface by <see cref="LatchCopy"/>.
    /// </summary>
    public static SharedSurface Import(IGraphicsDevice device, SharedSurfaceDescriptor descriptor,
        string name = "SharedSurface(import)")
    {
        if (descriptor.DeviceSurface != null)
        {
            return TakeFromDevice(device, descriptor);
        }

        if (descriptor.HandleType == SharedHandleType.HostMemory)
        {
            return ImportHostMemory(device, descriptor, name);
        }

        var surface = ImportSingle(device, descriptor, name);
        if (descriptor.Others is { Length: > 0 } others)
        {
            surface._others = new SharedSurface[others.Length];
            try
            {
                for (var i = 0; i < others.Length; i++)
                {
                    surface._others[i] = ImportSingle(device, others[i], name);
                }
            }
            catch
            {
                surface.Dispose();
                throw;
            }
        }

        return surface;
    }

    private static SharedSurface TakeFromDevice(IGraphicsDevice device, SharedSurfaceDescriptor descriptor)
    {
        if (descriptor.DeviceSurface is not SharedSurface producer
            || !ReferenceEquals(producer.GraphicsDevice.MainDevice, device.MainDevice))
        {
            throw new NotSupportedException("The surface was made on another logical device; a surface shared across " +
                                            "devices goes through handles (CreateExportable).");
        }

        var surface = Take(device, producer);
        if (producer._others.Length > 0)
        {
            surface._others = new SharedSurface[producer._others.Length];
            try
            {
                for (var i = 0; i < producer._others.Length; i++)
                {
                    surface._others[i] = Take(device, producer._others[i]);
                }
            }
            catch
            {
                surface.Dispose();
                throw;
            }
        }

        return surface;
    }

    // Frames in memory of the process are copied into the surface itself, which is sampled as its latched copy. It is
    // not sampled before the first copy, which takes it out of its first layout.
    private static SharedSurface ImportHostMemory(IGraphicsDevice device, SharedSurfaceDescriptor descriptor, string name)
    {
        if (descriptor.Format.PlaneCount > 1)
        {
            throw new NotSupportedException($"Frames of {descriptor.Format} are not shared through memory of the process.");
        }

        var description = BuildDescription(descriptor.Width, descriptor.Height, descriptor.Format, null);
        var surface = new SharedSurface(device, description, null, null, name);
        try
        {
            surface._hostFrames = new HostFrameImport(device, descriptor);
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        surface.Descriptor = descriptor;
        return surface;
    }

    private static SharedSurface ImportSingle(IGraphicsDevice device, SharedSurfaceDescriptor descriptor, string name)
    {
        if (!CanImport(device, descriptor.HandleType))
        {
            throw new NotSupportedException($"{device.Adapter.AdapterProperties.DeviceName} cannot import timeline " +
                                            $"semaphores from {ToSemaphoreHandleType(descriptor.HandleType)} handles, " +
                                            "so it cannot import a surface shared through them.");
        }

        var memHandleType = ToMemoryHandleType(descriptor.HandleType);
        var useFd = IsFdHandle(descriptor.HandleType);
        var description = BuildDescription(descriptor.Width, descriptor.Height, descriptor.Format,
            descriptor.YCbCrConversion);

        var externalInfo = new ExternalMemoryImageCreateInfo { HandleTypes = memHandleType };
        var duplicate = -1;
        Func<VulkanImage, object> allocFactory = image => useFd
            ? (object)new ImportMemoryFdInfoKHR
            {
                HandleType = memHandleType,
                Fd = duplicate = DuplicateForImport(descriptor.MemoryHandle),
                PNext = new MemoryDedicatedAllocateInfo { Image = image }
            }
            : new ImportMemoryWin32HandleInfoKHR
            {
                HandleType = memHandleType,
                Handle = (nuint)descriptor.MemoryHandle,
                PNext = new MemoryDedicatedAllocateInfo { Image = image }
            };

        var surface = new SharedSurface(device, description, externalInfo, allocFactory, name, () =>
        {
            if (duplicate >= 0)
            {
                PosixInterop.Close(duplicate);
            }
        });
        surface._useFd = useFd;
        surface._ownsHandles = false;
        try
        {
            surface.AcquireFromProducer();

            if (descriptor.ProduceSemaphoreHandle != IntPtr.Zero)
            {
                surface._produceSemaphore = surface.ImportSemaphore(descriptor.ProduceSemaphoreHandle);
            }
            if (descriptor.ConsumeSemaphoreHandle != IntPtr.Zero)
            {
                surface._consumeSemaphore = surface.ImportSemaphore(descriptor.ConsumeSemaphoreHandle);
            }
        }
        catch
        {
            surface.Dispose();
            throw;
        }

        surface.Descriptor = descriptor;
        return surface;
    }

    private void AcquireFromProducer()
    {
        var device = GraphicsDevice;
        var family = device.MainDevice.QueueFamilyContainer.GetFamilyInfo(QueueFlagBits.GraphicsBit).FamilyIndex;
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
            Image = this.GetImage(),
            SubresourceRange = new ImageSubresourceRange
            {
                AspectMask = ImageAspectFlagBits.ColorBit,
                LevelCount = 1,
                LayerCount = 1
            }
        };

        var commandBuffer = device.BeginSingleTimeCommand();
        commandBuffer.PipelineBarrier2(new DependencyInfo
        {
            ImageMemoryBarrierCount = 1,
            PImageMemoryBarriers = new[] { barrier }
        });
        device.EndSingleTimeCommand(commandBuffer);
        Layout = TextureLayout.ShaderRead;
    }

    private IntPtr ExportMemoryHandle(ExternalMemoryHandleTypeFlagBits memHandleType)
    {
        var logical = GraphicsDevice.LogicalDevice;
        Result res;
        if (!_useFd)
        {
            var getInfo = new MemoryGetWin32HandleInfoKHR { Memory = this.Vulkan.Memory, HandleType = memHandleType };
            res = logical.GetMemoryWin32HandleKHR(getInfo, out var handle);
            if (res != Result.Success) { Dispose(); throw new Exception($"failed to export memory win32 handle: {res}"); }
            return (nint)handle;
        }
        var getFdInfo = new MemoryGetFdInfoKHR { Memory = this.Vulkan.Memory, HandleType = memHandleType };
        res = logical.GetMemoryFdKHR(getFdInfo, out var fd);
        if (res != Result.Success) { Dispose(); throw new Exception($"failed to export memory fd: {res}"); }
        return (nint)fd;
    }

    private IntPtr CreateExportableSemaphore(out Semaphore semaphore)
    {
        var logical = GraphicsDevice.LogicalDevice;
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
        var logical = GraphicsDevice.LogicalDevice;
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

    private static SharedHandleType DefaultHandleType => IsWindows ? SharedHandleType.OpaqueWin32 : SharedHandleType.OpaqueFd;

    private static bool IsFdHandle(SharedHandleType type) => type == SharedHandleType.OpaqueFd;

    private static ExternalSemaphoreHandleTypeFlagBits ToSemaphoreHandleType(SharedHandleType type) => IsFdHandle(type)
        ? ExternalSemaphoreHandleTypeFlagBits.OpaqueFdBit
        : ExternalSemaphoreHandleTypeFlagBits.OpaqueWin32Bit;

    private static ExternalMemoryHandleTypeFlagBits ToMemoryHandleType(SharedHandleType type) => type switch
    {
        SharedHandleType.OpaqueWin32 => ExternalMemoryHandleTypeFlagBits.OpaqueWin32Bit,
        SharedHandleType.OpaqueFd => ExternalMemoryHandleTypeFlagBits.OpaqueFdBit,
        SharedHandleType.D3D11Texture => ExternalMemoryHandleTypeFlagBits.D3d11TextureBit,
        SharedHandleType.D3D12Resource => ExternalMemoryHandleTypeFlagBits.D3d12ResourceBit,
        SharedHandleType.DmaBuf => ExternalMemoryHandleTypeFlagBits.DmaBufBitExt,
        _ => ExternalMemoryHandleTypeFlagBits.OpaqueWin32Bit
    };

    private static TextureDescription BuildDescription(uint width, uint height, SurfaceFormat format,
        YCbCrConversion conversion) => new()
    {
        YCbCrConversion = conversion,
        Dimension = TextureDimension.Texture2D,
        Width = width,
        Height = height,
        Depth = 1,
        ArrayLayers = 1,
        MipLevels = 1,
        Format = format,
        Samples = MSAALevel.None,
        Usage = TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.CopySource,
        SharingMode = TextureSharing.Exclusive,
        ImageTiling = TextureTiling.Optimal,
        InitialLayout = TextureLayout.Undefined,
        DesiredImageLayout = TextureLayout.ShaderRead,
        ImageAspect = TextureAspects.Color
    };

    private static int DuplicateForImport(IntPtr handle)
    {
        var fd = PosixInterop.Dup((int)handle);
        if (fd < 0)
        {
            throw new Exception($"failed to duplicate the shared descriptor {handle} for import: errno {Marshal.GetLastPInvokeError()}");
        }

        return fd;
    }

    private void CloseSharedHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        if (_useFd) PosixInterop.Close((int)handle);
        else Win32Interop.CloseHandle(handle);
    }

    protected override void Dispose(bool disposeManaged)
    {
        lock (_shareLock)
        {
            _gone = true;
            if (_takers > 0)
            {
                _freeWhenLetGo = true;
                return;
            }
        }

        Free(disposeManaged);
    }

    private void Free(bool disposeManaged)
    {
        foreach (var other in _others)
        {
            other?.Dispose();
        }

        _others = [];
        _copy?.Dispose();
        _copy = null;
        foreach (var kept in _dmaBufs)
        {
            kept.Image.Dispose();
        }

        _dmaBufs.Clear();
        _hostFrames?.Dispose();
        _hostFrames = null;
        WaitForLastWrite();
        _writeStaging?.Dispose();
        _writeStaging = null;
        var logical = GraphicsDevice.LogicalDevice;
        if (_ownsSemaphores)
        {
            if (_produceSemaphore != null) logical.DestroySemaphore(_produceSemaphore);
            if (_consumeSemaphore != null) logical.DestroySemaphore(_consumeSemaphore);
        }

        _produceSemaphore = null;
        _consumeSemaphore = null;

        if (_ownsHandles)
        {
            CloseSharedHandle(_memoryHandle); _memoryHandle = IntPtr.Zero;
            CloseSharedHandle(_produceHandle); _produceHandle = IntPtr.Zero;
            CloseSharedHandle(_consumeHandle); _consumeHandle = IntPtr.Zero;
        }

        base.Dispose(disposeManaged);
        var producer = _producer;
        _producer = null;
        producer?.LetGo();
    }
}
