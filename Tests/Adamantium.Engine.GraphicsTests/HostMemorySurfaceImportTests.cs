using System;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Frames a producer copies into memory of the process, taken by a consumer on another device: imported as a
/// shared surface, the newest frame lands in it as each one comes - from the slots imported as buffers, or through a
/// staging buffer where the device takes no memory of the process.</summary>
[TestFixture]
public class HostMemorySurfaceImportTests
{
    private const uint Size = 8;

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void AnImportedRing_ShowsEachNewFrame_AsItComes()
    {
        var device = GpuFixture.Main.DeviceOf(GpuFixture.CreateRenderDevice());
        using var presenter = CreatePresenter(device);
        var consumer = new RecordingSurfaceConsumer();
        using var producer = new HostMemorySurfaceProducer(consumer, SurfaceFormat.B8G8R8A8.UNorm);
        device.ClearColor = Colors.Red;
        Produce(device, presenter, producer);
        Produce(device, presenter, producer);
        Assert.That(consumer.Bound, Has.Count.EqualTo(1), "the ring is handed over with its first frame");

        var viewer = GpuFixture.Main.DeviceOf(GpuFixture.CreateRenderDevice());
        using (var probe = new HostFrameImport(viewer, GpuFixture.Main.ImportedFrameRings, consumer.Bound[0]))
        {
            // RADV takes none of the memory shared through a file, on either side; the staging test is the one for it.
            Assume.That(probe.ImportsSlots, Is.True, "the device takes no memory of the process");
        }

        using var viewerPresenter = CreatePresenter(viewer);
        using var taken = SharedSurface.Import(viewer, consumer.Bound[0]);
        Assert.That(taken.FrameCopy, Is.Null, "nothing before the first copy");
        View(viewer, viewerPresenter, taken);
        var first = PixelAt(taken.FrameCopy, 3, 5);

        device.ClearColor = Colors.Lime;
        Produce(device, presenter, producer);
        View(viewer, viewerPresenter, taken);

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "the first frame, red");
            Assert.That(PixelAt(taken.FrameCopy, 3, 5), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the next, green");
        });
    }

    [Test]
    public void ThroughAStagingBuffer_TheFramesLandTheSame_AndTheSlotsAreGivenBack()
    {
        var device = GpuFixture.Main.DeviceOf(GpuFixture.CreateRenderDevice());
        using var presenter = CreatePresenter(device);
        var consumer = new RecordingSurfaceConsumer();
        using var producer = new HostMemorySurfaceProducer(consumer, SurfaceFormat.B8G8R8A8.UNorm);
        device.ClearColor = Colors.Red;
        Produce(device, presenter, producer);
        Produce(device, presenter, producer);

        var viewer = GpuFixture.Main.DeviceOf(GpuFixture.CreateRenderDevice());
        using var target = SharedSurface.CreateInDevice(viewer, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);
        using var import = new HostFrameImport(viewer, GpuFixture.Main.ImportedFrameRings, consumer.Bound[0], importSlots: false);
        var firstFrame = import.CopyNewestInto(viewer, target);
        viewer.DeviceWaitIdle();
        var first = PixelAt(target, 3, 5);

        device.ClearColor = Colors.Lime;
        ulong[] copied = new ulong[4];
        for (var frame = 0; frame < copied.Length; frame++)
        {
            Produce(device, presenter, producer);
            copied[frame] = import.CopyNewestInto(viewer, target);
            viewer.DeviceWaitIdle();
        }

        Assert.Multiple(() =>
        {
            Assert.That(import.ImportsSlots, Is.False);
            Assert.That(firstFrame, Is.EqualTo(2ul), "the newer of the two frames made");
            Assert.That(first, Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "the first frame, red");
            Assert.That(PixelAt(target, 3, 5), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the newest, green");
            Assert.That(copied, Is.EqualTo(new ulong[] { 3, 4, 5, 6 }), "more frames than slots: they were given back");
        });
    }

    // The producer's side the same way round: where the device does not import the slots (RADV), the frames are copied
    // into buffers of its own and from there into the slots - and land the same.
    [Test]
    public void ThroughTheProducersOwnBuffers_TheFramesLandTheSame_AndTheSlotsAreGivenBack()
    {
        var device = GpuFixture.Main.DeviceOf(GpuFixture.CreateRenderDevice());
        using var presenter = CreatePresenter(device);
        var consumer = new RecordingSurfaceConsumer();
        using var producer = new HostMemorySurfaceProducer(consumer, SurfaceFormat.B8G8R8A8.UNorm, 0, 0, 3,
            importSlots: false);
        device.ClearColor = Colors.Red;
        Produce(device, presenter, producer);
        Produce(device, presenter, producer);

        var viewer = GpuFixture.Main.DeviceOf(GpuFixture.CreateRenderDevice());
        using var target = SharedSurface.CreateInDevice(viewer, Size, Size, SurfaceFormat.B8G8R8A8.UNorm);
        using var import = new HostFrameImport(viewer, GpuFixture.Main.ImportedFrameRings, consumer.Bound[0], importSlots: false);
        var firstFrame = import.CopyNewestInto(viewer, target);
        viewer.DeviceWaitIdle();
        var first = PixelAt(target, 3, 5);

        device.ClearColor = Colors.Lime;
        ulong[] copied = new ulong[4];
        for (var frame = 0; frame < copied.Length; frame++)
        {
            Produce(device, presenter, producer);
            copied[frame] = import.CopyNewestInto(viewer, target);
            viewer.DeviceWaitIdle();
        }

        Assert.Multiple(() =>
        {
            Assert.That(firstFrame, Is.EqualTo(2ul), "the newer of the two frames made");
            Assert.That(first, Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "the first frame, red");
            Assert.That(PixelAt(target, 3, 5), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the newest, green");
            Assert.That(copied, Is.EqualTo(new ulong[] { 3, 4, 5, 6 }), "more frames than slots: they were given back");
        });
    }

    // Slots of the largest screen's frame: a smaller frame is new descriptors of the same memory, handed over with its
    // first frame in it, and the surfaces of both sizes take their own frames from the one ring.
    [Test]
    public void ANewSizeThatFits_IsTheSameRing_AndEachSizeTakesItsOwnFrames()
    {
        var device = GpuFixture.Main.DeviceOf(GpuFixture.CreateRenderDevice());
        using var presenter = CreatePresenter(device);
        var consumer = new RecordingSurfaceConsumer();
        using var producer =
            new HostMemorySurfaceProducer(consumer, SurfaceFormat.B8G8R8A8.UNorm, 2 * Size, 2 * Size);
        device.ClearColor = Colors.Red;
        Produce(device, presenter, producer);
        Produce(device, presenter, producer);
        device.ClearColor = Colors.Lime;
        Produce(device, presenter, producer, Size / 2, Size / 2);
        Produce(device, presenter, producer, Size / 2, Size / 2);

        var viewer = GpuFixture.CreateRenderDevice();
        using var viewerPresenter = CreatePresenter(viewer);
        using var whole = SharedSurface.Import(viewer, consumer.Bound[0]);
        using var half = SharedSurface.Import(viewer, consumer.Bound[^1]);
        View(viewer, viewerPresenter, whole);
        View(viewer, viewerPresenter, half);

        Assert.Multiple(() =>
        {
            Assert.That(consumer.Bound, Has.Count.EqualTo(2), "one hand-over a size");
            Assert.That(consumer.Bound[1].MemoryPath, Is.EqualTo(consumer.Bound[0].MemoryPath), "the same memory");
            Assert.That((consumer.Bound[1].Width, consumer.Bound[1].Height), Is.EqualTo((Size / 2, Size / 2)));
            Assert.That(PixelAt(whole.FrameCopy, 3, 5), Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "the whole size's frame, red");
            Assert.That(PixelAt(half.FrameCopy, 1, 2, Size / 2), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the half size's, green");
        });
    }

    [Test]
    public void AFrameLargerThanTheSlots_GetsANewRing()
    {
        var device = GpuFixture.Main.DeviceOf(GpuFixture.CreateRenderDevice());
        // No screen told: the slots are half again a 32 by 32 frame, rounded up to the device's alignment - 64 KiB at
        // most; a 160 by 160 frame (100 KiB) fits in none of them.
        using var presenter = CreatePresenter(device, 160);
        var consumer = new RecordingSurfaceConsumer();
        using var producer = new HostMemorySurfaceProducer(consumer, SurfaceFormat.B8G8R8A8.UNorm);
        Produce(device, presenter, producer, 32, 32);
        Produce(device, presenter, producer, 32, 32);
        Assume.That(consumer.Bound[0].AllocationSize, Is.LessThan(160ul * 160 * 4), "the device aligns to 64 KiB or less");
        Produce(device, presenter, producer, 160, 160);
        Produce(device, presenter, producer, 160, 160);

        Assert.Multiple(() =>
        {
            Assert.That(consumer.Bound, Has.Count.EqualTo(2));
            Assert.That(consumer.Bound[1].MemoryPath, Is.Not.EqualTo(consumer.Bound[0].MemoryPath), "a new ring");
            Assert.That(consumer.Bound[1].AllocationSize, Is.GreaterThan(consumer.Bound[0].AllocationSize));
        });
    }

    private static GraphicsPresenter CreatePresenter(IGraphicsDevice device, uint size = Size)
    {
        var parameters = new PresentationParameters(PresenterType.RenderTarget, size, size, IntPtr.Zero);
        return device.CreatePresenter(parameters, "host_memory_import");
    }

    private static void Produce(IGraphicsDevice device, GraphicsPresenter presenter, HostMemorySurfaceProducer producer,
        uint width = Size, uint height = Size)
    {
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.Presenter = presenter;
        Assert.That(device.BeginDraw(), Is.True);
        device.EndDraw();
        producer.Produce(device, ((RenderTargetGraphicsPresenter)presenter).ResolveTexture, width, height, inDevice: false);
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        producer.NoteSubmitted();
        device.DeviceWaitIdle();
        producer.NoteSubmitted();
    }

    private static void View(IGraphicsDevice device, GraphicsPresenter presenter, SharedSurface surface)
    {
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.Presenter = presenter;
        Assert.That(device.BeginDraw(beforeRenderPass: () => surface.CopyNewestFrame(device)), Is.True);
        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        device.DeviceWaitIdle();
    }

    private static byte[] PixelAt(ITexture texture, int x, int y, uint width = Size)
    {
        using var image = texture.ToImage(0, 0);
        var pixel = new byte[4];
        Marshal.Copy(image.DataPointer + (int)((y * width + x) * 4), pixel, 0, 4);
        return pixel;
    }
}
