using System;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Vulkan;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>
/// The consumer side of a shared surface: a frame is taken once, however many draws sample it. Taken twice, it was
/// signaled on the consume timeline twice with the same value, which Vulkan forbids.
/// </summary>
[TestFixture]
public class SharedSurfaceConsumerTests
{
    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void ANewFrame_IsHandedOutOnce_WhoeverAsks()
    {
        var device = CreateSharingDevice();
        using var surface = SharedSurface.CreateExportable(device, 4, 4, SurfaceFormat.B8G8R8A8.UNorm);

        Assert.That(surface.TakeNewFrame(), Is.Zero, "nothing produced yet");
        Assert.That(surface.HasFrameDone, Is.False);

        Produce(device, surface, 1);
        Assert.That(surface.HasFrameDone, Is.True);
        Assert.That(surface.TakeNewFrame(), Is.EqualTo(1));
        Assert.That(surface.HasFrameDone, Is.False, "taken already");
        Assert.That(surface.TakeNewFrame(), Is.Zero, "the same frame, asked for again");

        Produce(device, surface, 2);
        Assert.That(surface.TakeNewFrame(), Is.EqualTo(2));
    }

    // The consumer sampled the surface itself, so a frame drawn again while nothing new came raced the producer's next
    // write. It samples a copy now, made once per new frame, and the consume timeline moves only once that copy is done.
    [Test]
    public void ANewFrame_IsCopiedOnce_AndReleasedToTheProducerOnlyByTheCopy()
    {
        var device = CreateSharingDevice();
        var prms = new PresentationParameters(PresenterType.RenderTarget, 4, 4, IntPtr.Zero);
        using var presenter = device.CreatePresenter(prms, "shared_surface_copy");
        using var surface = SharedSurface.CreateExportable(device, 4, 4, SurfaceFormat.B8G8R8A8.UNorm);
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.Presenter = presenter;

        Frame(device, presenter, surface);
        Assert.That(surface.FrameCopy, Is.Null, "nothing produced yet");

        Produce(device, surface, 1);
        Frame(device, presenter, surface);
        var copy = surface.FrameCopy;
        Assert.That(copy, Is.Not.Null);
        Assert.That(surface.ConsumeValue, Is.EqualTo(1ul));

        Frame(device, presenter, surface);
        Assert.That(surface.FrameCopy, Is.SameAs(copy), "the copy texture is made once, not per frame");

        Produce(device, surface, 2);
        Frame(device, presenter, surface);
        Assert.That(surface.ConsumeValue, Is.EqualTo(2ul));
    }

    // What a panel does: the producer exports, the consumer copies through its own import of the same memory.
    [Test]
    public void AnImport_CopiesTheFrame_AndReleasesItToTheProducer()
    {
        var device = CreateSharingDevice();
        var prms = new PresentationParameters(PresenterType.RenderTarget, 4, 4, IntPtr.Zero);
        using var presenter = device.CreatePresenter(prms, "shared_surface_import_copy");
        using var surface = SharedSurface.CreateExportable(device, 4, 4, SurfaceFormat.B8G8R8A8.UNorm);
        using var import = SharedSurface.Import(device, surface.Descriptor);
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.Presenter = presenter;

        Produce(device, surface, 1);
        Frame(device, presenter, import);

        Assert.That(import.FrameCopy, Is.Not.Null);
        Assert.That(surface.ConsumeValue, Is.EqualTo(1ul), "the producer's own handle sees the import's release");
    }

    // Two surfaces: the producer writes one while the panel copies the other. The panel copies the newest frame and gives
    // back both - the older one too, which nobody will read, or the producer could never write it again.
    [Test]
    public void OfTwoSurfaces_TheNewestFrameIsCopied_AndBothAreGivenBack()
    {
        var device = CreateSharingDevice();
        var prms = new PresentationParameters(PresenterType.RenderTarget, 4, 4, IntPtr.Zero);
        using var presenter = device.CreatePresenter(prms, "shared_surface_two_buffers");
        using var surface = SharedSurface.CreateExportable(device, 4, 4, SurfaceFormat.B8G8R8A8.UNorm, bufferCount: 2);
        using var import = SharedSurface.Import(device, surface.Descriptor);
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.Presenter = presenter;

        Assert.That(import.BufferCount, Is.EqualTo(2), "the import takes both surfaces");

        Produce(device, surface.SurfaceAt(0), 1);
        Produce(device, surface.SurfaceAt(1), 2);
        Frame(device, presenter, import);

        Assert.Multiple(() =>
        {
            Assert.That(import.FrameCopy, Is.Not.Null);
            Assert.That(surface.SurfaceAt(1).ConsumeValue, Is.EqualTo(2ul), "the newest frame is the one copied");
            Assert.That(surface.SurfaceAt(0).ConsumeValue, Is.EqualTo(1ul), "the older frame is given back unread");
            Assert.That(import.TakeNewFrame(), Is.Zero, "and nothing newer is left");
        });

        Produce(device, surface.SurfaceAt(0), 3);
        Frame(device, presenter, import);
        Assert.That(surface.SurfaceAt(0).ConsumeValue, Is.EqualTo(3ul), "the next frame, written over the older one, comes through");
    }

    // A panel on the producer's own logical device: the surface is taken as it is, with no handles - also on a device
    // that exports none - and the frame comes through and goes back as through an import.
    [Test]
    public void ASurfaceOfTheSameDevice_IsTakenAsItIs_CopiedAndGivenBack()
    {
        var device = GpuFixture.CreateRenderDevice();
        var prms = new PresentationParameters(PresenterType.RenderTarget, 4, 4, IntPtr.Zero);
        using var presenter = device.CreatePresenter(prms, "shared_surface_in_device");
        using var surface = SharedSurface.CreateInDevice(device, 4, 4, SurfaceFormat.B8G8R8A8.UNorm, bufferCount: 2);
        using var taken = SharedSurface.Import(device, surface.Descriptor);
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.Presenter = presenter;

        Assert.Multiple(() =>
        {
            Assert.That(surface.Descriptor.MemoryHandle, Is.EqualTo(IntPtr.Zero), "no handle is made");
            Assert.That(taken.BufferCount, Is.EqualTo(2));
            Assert.That(((VulkanSharedSurfaceImplementation)taken.SurfaceAt(1).Sharing).ProduceSemaphore,
                Is.SameAs(((VulkanSharedSurfaceImplementation)surface.SurfaceAt(1).Sharing).ProduceSemaphore));
        });

        Produce(device, surface.SurfaceAt(0), 1);
        Produce(device, surface.SurfaceAt(1), 2);
        Frame(device, presenter, taken);

        Assert.Multiple(() =>
        {
            Assert.That(taken.FrameCopy, Is.Not.Null);
            Assert.That(surface.SurfaceAt(1).ConsumeValue, Is.EqualTo(2ul), "the newest frame is the one copied");
            Assert.That(surface.SurfaceAt(0).ConsumeValue, Is.EqualTo(1ul), "the older frame is given back unread");
        });
    }

    // The producer retires a surface while the panel still holds what it took: what it took stays alive until it lets go.
    [Test]
    public void ASurfaceOfTheSameDevice_DisposedByItsProducer_LastsUntilTheTakerLetsGo()
    {
        var device = GpuFixture.CreateRenderDevice();
        var surface = SharedSurface.CreateInDevice(device, 4, 4, SurfaceFormat.B8G8R8A8.UNorm);
        var taken = SharedSurface.Import(device, surface.Descriptor);
        Produce(device, surface, 1);

        surface.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(surface.IsDisposed, Is.True);
            Assert.That(taken.ProduceValue, Is.EqualTo(1ul), "the timeline is still there to read");
            Assert.Throws<NotSupportedException>(() => SharedSurface.Import(device, surface.Descriptor),
                "a disposed surface is not taken again");
        });

        taken.Dispose();
        device.DeviceWaitIdle();
    }

    private static IGraphicsDevice CreateSharingDevice()
    {
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(SharedSurface.CanExport(device) && SharedSurface.CanImport(device), Is.True,
            $"{device.Adapter.Name} cannot share timeline semaphores");
        return device;
    }

    private static void Frame(IGraphicsDevice device, GraphicsPresenter presenter, SharedSurface surface)
    {
        Assert.That(device.BeginDraw(beforeRenderPass: () => surface.CopyNewestFrame(device)), Is.True);
        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        device.DeviceWaitIdle();
    }

    private static void Produce(IGraphicsDevice device, SharedSurface surface, ulong frame)
    {
        var result = GpuFixture.Main.DeviceOf(device).LogicalDevice.SignalSemaphore(new SemaphoreSignalInfo
        {
            Semaphore = ((VulkanSharedSurfaceImplementation)surface.Sharing).ProduceSemaphore,
            Value = frame
        });
        Assert.That(result, Is.EqualTo(Result.Success));
    }
}
