using System;
using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using NUnit.Framework;
using VulkanImage = Adamantium.Vulkan.Core.Image;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>
/// A producer whose frames are textures of another API on the same adapter - a web page drawn by Chromium into a D3D11
/// texture - has them copied into a surface of the consumer's device: what the device takes, and what is refused before
/// the handle is touched. The copy itself is checked where such a texture is made, by the WebView's tests.
/// </summary>
[TestFixture]
public class SharedSurfaceCopyFromTests
{
    private const uint Size = 4;

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void TheAdapter_OnWindows_IsNamedByItsLuid()
    {
        Assume.That(OperatingSystem.IsWindows(), "a LUID names an adapter on Windows");
        var device = GpuFixture.CreateRenderDevice();

        Assert.That(device.Adapter.Luid, Is.Not.Null.And.Not.EqualTo(0L));
    }

    [Test]
    public void AD3D11Texture_InTheSurfacesFormat_IsTaken_WhereTheDeviceImportsWin32Memory()
    {
        var device = GpuFixture.CreateRenderDevice();
        var imports = OperatingSystem.IsWindows()
                      && GpuFixture.Main.IsExtensionEnabled(Constants.VK_KHR_EXTERNAL_MEMORY_WIN32_EXTENSION_NAME);

        Assert.That(SharedSurface.CanCopyFrom(device, SharedHandleType.D3D11Texture, SurfaceFormat.B8G8R8A8.UNorm),
            Is.EqualTo(imports));
    }

    [Test]
    public void AnOpaqueHandle_IsNotATextureToCopyFrom()
    {
        var device = GpuFixture.CreateRenderDevice();

        Assert.Multiple(() =>
        {
            Assert.That(SharedSurface.CanCopyFrom(device, SharedHandleType.OpaqueWin32, SurfaceFormat.B8G8R8A8.UNorm), Is.False);
            Assert.That(SharedSurface.CanCopyFrom(device, SharedHandleType.OpaqueFd, SurfaceFormat.B8G8R8A8.UNorm), Is.False);
        });
    }

    // As when the back end is changed with a web page open, whose browser still draws into the textures of the last one.
    [Test]
    public void AnIOSurface_IsRefused_BeforeTheHandleIsTouched()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);

        Assert.Multiple(() =>
        {
            Assert.That(SharedSurface.CanCopyFrom(device, SharedHandleType.IOSurface, SurfaceFormat.B8G8R8A8.UNorm), Is.False);
            Assert.Throws<NotSupportedException>(() => surface.CopyFrom(device, IntPtr.Zero, SharedHandleType.IOSurface,
                Size, Size, [new Rectangle<int>(0, 0, 2, 2)], 1));
            Assert.That(surface.WriteRegions(device, [new TextureRegionUpdate(0, 0, 0, 0, 1, 1, new byte[4])], 1),
                Is.True, "frame 1 is still the next to write");
        });
    }

    [Test]
    public void RegionsOutsideTheSurface_CopyNothing_SayNothingWasWritten_AndLeaveTheHandleAlone()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);

        var wrote = surface.CopyFrom(device, IntPtr.Zero, SharedHandleType.D3D11Texture, Size, Size,
            [new Rectangle<int>((int)Size, 0, 2, 2), new Rectangle<int>(0, 0, 0, 3)], 1);

        Assert.Multiple(() =>
        {
            Assert.That(wrote, Is.False);
            Assert.That(surface.ProduceValue, Is.EqualTo(0ul));
            Assert.That(surface.WriteRegions(device, [new TextureRegionUpdate(0, 0, 0, 0, 1, 1, new byte[4])], 1),
                Is.True, "frame 1 is still the next to write");
        });
    }

    [Test]
    public void AFrame_NotPastTheLastOneWritten_IsRefused_BeforeTheHandleIsTouched()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);

        Assert.Throws<ArgumentOutOfRangeException>(() => surface.CopyFrom(device, IntPtr.Zero,
            SharedHandleType.D3D11Texture, Size, Size, [new Rectangle<int>(0, 0, 2, 2)], 0));
    }

    [Test]
    public void TheConsumersSide_IsNotCopiedInto()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var producer = SharedSurface.CreateInDevice(device, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);
        using var consumer = SharedSurface.Import(device, producer.Descriptor);

        Assert.Throws<InvalidOperationException>(() => consumer.CopyFrom(device, IntPtr.Zero,
            SharedHandleType.D3D11Texture, Size, Size, [new Rectangle<int>(0, 0, 2, 2)], 1));
    }

    [Test]
    public void TheAdapter_OnLinux_IsNamedByItsRenderNode_WhereItHasOne()
    {
        Assume.That(OperatingSystem.IsLinux(), "a render node names a GPU on Linux");
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(device.Adapter.RenderNode, Is.Not.Null, "a software device has no render node");

        Assert.That(device.Adapter.RenderNode, Does.Match(@"^/dev/dri/renderD\d+$"));
    }

    [Test]
    public void ADmaBuf_IsTaken_WhereTheDeviceImportsOne()
    {
        var device = GpuFixture.CreateRenderDevice();
        var imports = OperatingSystem.IsLinux()
                      && GpuFixture.Main.IsExtensionEnabled(Constants.VK_EXT_EXTERNAL_MEMORY_DMA_BUF_EXTENSION_NAME)
                      && GpuFixture.Main.IsExtensionEnabled(Constants.VK_EXT_IMAGE_DRM_FORMAT_MODIFIER_EXTENSION_NAME);

        Assert.That(SharedSurface.CanCopyFrom(device, SharedHandleType.DmaBuf, SurfaceFormat.B8G8R8A8.UNorm),
            Is.EqualTo(imports));
    }

    // A linear BGRA DMA-BUF the device makes and imports is said to be taken, of its one plane; laid out otherwise - a
    // modifier no driver knows, or planes the modifier does not have - it is not.
    [Test]
    public void ADmaBufLayout_IsSaidToBeTaken_AsTheDeviceImportsIt()
    {
        var device = GpuFixture.CreateRenderDevice();
        const ulong invalidModifier = 0x00FF_FFFF_FFFF_FFFF;

        Assert.Multiple(() =>
        {
            Assert.That(SharedSurface.CanCopyFrom(device, SurfaceFormat.B8G8R8A8.UNorm, invalidModifier, 1, Size, Size),
                Is.False, "DRM_FORMAT_MOD_INVALID");
            Assert.That(SharedSurface.CanCopyFrom(device, SurfaceFormat.B8G8R8A8.UNorm, LinearDmaBuf.LinearModifier, 2,
                Size, Size), Is.False, "linear in two planes");
        });

        Assume.That(OperatingSystem.IsLinux(), "DMA-BUF is Linux's");
        Assume.That(SharedSurface.CanCopyFrom(device, SharedHandleType.DmaBuf, SurfaceFormat.B8G8R8A8.UNorm),
            "the device imports no DMA-BUF");
        using var texture = LinearDmaBuf.TryCreate(device, Size, Size, 0, 0, 255);
        Assume.That(texture, Is.Not.Null, "the device makes no DMA-BUF the CPU writes");
        Assert.That(SharedSurface.CanCopyFrom(device, SurfaceFormat.B8G8R8A8.UNorm, LinearDmaBuf.LinearModifier, 1,
            Size, Size), Is.True);
    }

    // Chromium's textures on Linux, made here: a DMA-BUF of the device's own, laid out row by row, its pixels written
    // from the CPU. The region asked for lands in the surface and nothing else does.
    [Test]
    public void ADmaBufTexture_ItsRegion_LandsInTheSurface()
    {
        Assume.That(OperatingSystem.IsLinux(), "DMA-BUF is Linux's");
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(SharedSurface.CanCopyFrom(device, SharedHandleType.DmaBuf, SurfaceFormat.B8G8R8A8.UNorm),
            "the device imports no DMA-BUF");
        using var texture = LinearDmaBuf.TryCreate(device, Size, Size, 0, 0, 255);
        Assume.That(texture, Is.Not.Null, "the device makes no DMA-BUF the CPU writes");
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);
        surface.WriteRegions(device, [new TextureRegionUpdate(0, 0, 0, 0, Size, Size, new byte[Size * Size * 4])], 1);
        device.DeviceWaitIdle();
        GiveBack(device, surface, 1);

        var wrote = surface.CopyFrom(device, [new DmaBufPlane(texture.Fd, texture.Offset, texture.Stride)],
            LinearDmaBuf.LinearModifier, Size, Size, [new Rectangle<int>(1, 1, 2, 2)], 2);

        Assert.Multiple(() =>
        {
            Assert.That(wrote, Is.True);
            Assert.That(surface.ProduceValue, Is.EqualTo(2ul), "done when the call returns");
            Assert.That(PixelAt(surface, 1, 2), Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "red, in the region");
            Assert.That(PixelAt(surface, 3, 0), Is.EqualTo(new byte[] { 0, 0, 0, 0 }), "outside it, as before");
        });
    }

    // A producer draws its frames into a few buffers in turn: one drawn into again is the image imported before, given
    // back to it between the copies - and the copy shows what was drawn since.
    [Test]
    public void ABufferDrawnIntoAgain_IsTheImageImportedBefore_AndItsNewFrameComes()
    {
        Assume.That(OperatingSystem.IsLinux(), "DMA-BUF is Linux's");
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(SharedSurface.CanCopyFrom(device, SharedHandleType.DmaBuf, SurfaceFormat.B8G8R8A8.UNorm),
            "the device imports no DMA-BUF");
        using var texture = LinearDmaBuf.TryCreate(device, Size, Size, 0, 0, 255);
        Assume.That(texture, Is.Not.Null, "the device makes no DMA-BUF the CPU writes");
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);
        DmaBufPlane[] planes = [new DmaBufPlane(texture.Fd, texture.Offset, texture.Stride)];
        Rectangle<int>[] whole = [new Rectangle<int>(0, 0, (int)Size, (int)Size)];

        surface.CopyFrom(device, planes, LinearDmaBuf.LinearModifier, Size, Size, whole, 1);
        var red = PixelAt(surface, 2, 2);
        GiveBack(device, surface, 1);
        texture.Fill(0, 255, 0);
        surface.CopyFrom(device, planes, LinearDmaBuf.LinearModifier, Size, Size, whole, 2);

        Assert.Multiple(() =>
        {
            Assert.That(red, Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "the first frame, red");
            Assert.That(PixelAt(surface, 2, 2), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the next, green");
            Assert.That(((VulkanSharedSurfaceImplementation)surface.Sharing).ImportedDmaBufCount, Is.EqualTo(1),
                "imported once");
        });
    }

    [Test]
    public void ADmaBuf_WithPlanesInTwoBuffers_IsRefused()
    {
        Assume.That(OperatingSystem.IsLinux(), "DMA-BUF is Linux's");
        var device = GpuFixture.CreateRenderDevice();
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);

        Assert.Throws<NotSupportedException>(() => surface.CopyFrom(device,
            [new DmaBufPlane(3, 0, Size * 4), new DmaBufPlane(4, 0, Size * 4)], LinearDmaBuf.LinearModifier, Size, Size,
            [new Rectangle<int>(0, 0, 2, 2)], 1));
    }

    // A producer may give each plane a descriptor of its own: two of one buffer are one buffer, and what refuses them is
    // that a linear image has one plane, not two.
    [Test]
    public void TwoDescriptorsOfOneBuffer_AreOneBuffer_AndThePlaneCountIsTheModifiers()
    {
        Assume.That(OperatingSystem.IsLinux(), "DMA-BUF is Linux's");
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(SharedSurface.CanCopyFrom(device, SharedHandleType.DmaBuf, SurfaceFormat.B8G8R8A8.UNorm),
            "the device imports no DMA-BUF");
        using var texture = LinearDmaBuf.TryCreate(device, Size, Size, 0, 0, 255);
        Assume.That(texture, Is.Not.Null, "the device makes no DMA-BUF the CPU writes");
        using var surface = SharedSurface.CreateInDevice(device, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);
        var second = PosixInterop.Dup(texture.Fd);
        try
        {
            var refused = Assert.Throws<NotSupportedException>(() => surface.CopyFrom(device,
                [new DmaBufPlane(texture.Fd, texture.Offset, texture.Stride), new DmaBufPlane(second, texture.Offset, texture.Stride)],
                LinearDmaBuf.LinearModifier, Size, Size, [new Rectangle<int>(0, 0, 2, 2)], 1));

            Assert.That(refused.Message, Does.Contain("in 2 planes"), "not as planes of two buffers");
        }
        finally
        {
            PosixInterop.Close(second);
        }
    }

    // What the copy waits for: the buffer's pending writes, handed over by the kernel as a sync file and taken by the
    // device as a semaphore - not left to the kernel driver's implicit sync, which not every driver has. (A buffer the
    // CPU wrote has none pending: the sync file is signaled already, and taking it is what is checked here.)
    [Test]
    public void ADmaBufsPendingWrites_AreTakenAsASemaphore()
    {
        Assume.That(OperatingSystem.IsLinux(), "DMA-BUF is Linux's");
        var device = GpuFixture.CreateRenderDevice();
        var features = GpuFixture.Main.GraphicsAdapter.GetBinarySemaphoreFeatures(
            ExternalSemaphoreHandleTypeFlagBits.SyncFdBit);
        Assume.That(features & ExternalSemaphoreFeatureFlagBits.ImportableBit,
            Is.Not.EqualTo((ExternalSemaphoreFeatureFlagBits)0),
            "the device takes no sync file");
        using var texture = LinearDmaBuf.TryCreate(device, Size, Size, 0, 0, 255);
        Assume.That(texture, Is.Not.Null, "the device makes no DMA-BUF the CPU writes");

        var drawn = VulkanSharedSurfaceImplementation.ImportPendingWrites(GpuFixture.Main.DeviceOf(device), texture.Fd);
        try
        {
            Assert.That(drawn, Is.Not.Null, "the kernel (6.0 and later) gives the writes as a sync file");
        }
        finally
        {
            if (drawn != null)
            {
                GpuFixture.Main.DeviceOf(device).LogicalDevice.DestroySemaphore(drawn);
            }
        }
    }

    [Test]
    public void TheLinearModifier_IsImportedInOnePlane_UpToTheDevicesSize()
    {
        Assume.That(OperatingSystem.IsLinux(), "DMA-BUF is Linux's");
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(SharedSurface.CanCopyFrom(device, SharedHandleType.DmaBuf, SurfaceFormat.B8G8R8A8.UNorm),
            "the device imports no DMA-BUF");
        const ImageUsageFlagBits usage = ImageUsageFlagBits.TransferSrcBit | ImageUsageFlagBits.SampledBit;
        var adapter = GpuFixture.Main.GraphicsAdapter;

        Assert.Multiple(() =>
        {
            Assert.That(adapter.ImportsDmaBuf(Format.B8G8R8A8_UNORM, usage, LinearDmaBuf.LinearModifier, 1, Size, Size),
                Is.True);
            Assert.That(adapter.ImportsDmaBuf(Format.B8G8R8A8_UNORM, usage, LinearDmaBuf.LinearModifier, 2, Size, Size),
                Is.False, "a linear image has one plane");
            Assert.That(adapter.ImportsDmaBuf(Format.B8G8R8A8_UNORM, usage, LinearDmaBuf.LinearModifier, 1,
                uint.MaxValue, Size), Is.False, "past the device's size");
        });
    }

    private static void GiveBack(IGraphicsDevice device, SharedSurface surface, ulong frame)
    {
        var result = GpuFixture.Main.DeviceOf(device).LogicalDevice.SignalSemaphore(new SemaphoreSignalInfo
        {
            Semaphore = ((VulkanSharedSurfaceImplementation)surface.Sharing).ConsumeSemaphore,
            Value = frame
        });
        Assert.That(result, Is.EqualTo(Result.Success));
    }

    private static byte[] PixelAt(ITexture texture, int x, int y)
    {
        using var image = texture.ToImage(0, 0);
        var pixel = new byte[4];
        Marshal.Copy(image.DataPointer + (int)((y * Size + x) * 4), pixel, 0, 4);
        return pixel;
    }

    // A BGRA image of the device, linear and exported as a DMA-BUF, filled with one color through a mapping.
    private sealed class LinearDmaBuf : IDisposable
    {
        public const ulong LinearModifier = 0;

        private readonly IGraphicsDevice device;
        private readonly VulkanImage image;
        private readonly DeviceMemory memory;
        private readonly uint width;
        private readonly uint height;
        private readonly ulong size;

        private LinearDmaBuf(IGraphicsDevice device, VulkanImage image, DeviceMemory memory, int fd, SubresourceLayout layout,
            uint width, uint height, ulong size)
        {
            this.device = device;
            this.image = image;
            this.memory = memory;
            this.width = width;
            this.height = height;
            this.size = size;
            Fd = fd;
            Offset = layout.Offset;
            Stride = (uint)(ulong)layout.RowPitch;
        }

        public int Fd { get; }

        public ulong Offset { get; }

        public uint Stride { get; }

        public static LinearDmaBuf TryCreate(IGraphicsDevice device, uint width, uint height, byte b, byte g, byte r)
        {
            const ExternalMemoryHandleTypeFlagBits dmaBuf = ExternalMemoryHandleTypeFlagBits.DmaBufBitExt;
            var logical = GpuFixture.Main.DeviceOf(device).LogicalDevice;
            var created = logical.CreateImage(new ImageCreateInfo
            {
                ImageType = ImageType._2d,
                Format = Format.B8G8R8A8_UNORM,
                Extent = new Extent3D { Width = width, Height = height, Depth = 1 },
                MipLevels = 1,
                ArrayLayers = 1,
                Samples = SampleCountFlagBits._1Bit,
                Tiling = ImageTiling.DrmFormatModifierExt,
                Usage = ImageUsageFlagBits.TransferSrcBit | ImageUsageFlagBits.SampledBit,
                SharingMode = SharingMode.Exclusive,
                InitialLayout = ImageLayout.Undefined,
                PNext = new ExternalMemoryImageCreateInfo
                {
                    HandleTypes = dmaBuf,
                    PNext = new ImageDrmFormatModifierListCreateInfoEXT
                    {
                        DrmFormatModifierCount = 1,
                        PDrmFormatModifiers = new[] { LinearModifier }
                    }
                }
            }, null, out var image);
            if (created != Result.Success)
            {
                return null;
            }

            logical.GetImageMemoryRequirements(image, out var requirements);
            var type = HostVisibleType(requirements.MemoryTypeBits);
            if (type < 0 || logical.AllocateMemory(new MemoryAllocateInfo
                {
                    AllocationSize = requirements.Size,
                    MemoryTypeIndex = (uint)type,
                    PNext = new ExportMemoryAllocateInfo
                    {
                        HandleTypes = dmaBuf,
                        PNext = new MemoryDedicatedAllocateInfo { Image = image }
                    }
                }, null, out var memory) != Result.Success)
            {
                logical.DestroyImage(image);
                return null;
            }

            logical.BindImageMemory(image, memory, 0);
            logical.GetImageSubresourceLayout(image, new ImageSubresource { AspectMask = ImageAspectFlagBits.MemoryPlane0BitExt },
                out var layout);
            if (logical.GetMemoryFdKHR(new MemoryGetFdInfoKHR { Memory = memory, HandleType = dmaBuf }, out var fd)
                != Result.Success)
            {
                logical.DestroyImage(image);
                logical.FreeMemory(memory);
                return null;
            }

            var texture = new LinearDmaBuf(device, image, memory, fd, layout, width, height, requirements.Size);
            if (!texture.Fill(b, g, r))
            {
                texture.Dispose();
                return null;
            }

            return texture;
        }

        /// <summary>Paints the whole buffer one color, through a mapping; false when it cannot be mapped.</summary>
        public bool Fill(byte b, byte g, byte r)
        {
            var row = new byte[width * 4];
            for (var x = 0; x < row.Length; x += 4)
            {
                row[x] = b;
                row[x + 1] = g;
                row[x + 2] = r;
                row[x + 3] = 255;
            }

            var logical = GpuFixture.Main.DeviceOf(device).LogicalDevice;
            if (logical.MapMemory(memory, 0, size, 0, out var mapped) != Result.Success || mapped == 0)
            {
                return false;
            }

            for (var y = 0u; y < height; y++)
            {
                Marshal.Copy(row, 0, (IntPtr)(mapped + (nuint)Offset + y * (nuint)Stride), row.Length);
            }

            logical.UnmapMemory(memory);
            return true;
        }

        public void Dispose()
        {
            PosixInterop.Close(Fd);
            var logical = GpuFixture.Main.DeviceOf(device).LogicalDevice;
            logical.DestroyImage(image);
            logical.FreeMemory(memory);
        }

        private static int HostVisibleType(uint typeBits)
        {
            const MemoryPropertyFlagBits wanted = MemoryPropertyFlagBits.HostVisibleBit | MemoryPropertyFlagBits.HostCoherentBit;
            var properties = GpuFixture.Main.GraphicsAdapter.Adapter.GetPhysicalDeviceMemoryProperties();
            for (var i = 0; i < properties.MemoryTypeCount; i++)
            {
                if ((typeBits & (1u << i)) != 0 && (properties.MemoryTypes.Span[i].PropertyFlags & wanted) == wanted)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
