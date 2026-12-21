using System.Diagnostics;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Remote;
using NUnit.Framework;

namespace Adamantium.UniverseHost.Tests;

/// <summary>The output a host draws for its viewer, in this process: what it hands the viewer as the graphics device
/// under it changes.</summary>
[TestFixture]
public class RemoteUniverseOutputTests
{
    private const uint Size = 64;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private GraphicsDeviceService _devices;
    private Universe _universe;
    private RemoteUniverseOutput _output;
    private WatchingViewer _viewer;

    [TearDown]
    public void ShutDown()
    {
        _universe?.ShutDown();
        _output?.Dispose();
        _devices?.Dispose();
        if (_viewer != null)
            DropSurfacesGiven();
    }

    // As after the graphics card was lost: the frames shared through memory go on, in a ring of the new device.
    [Test]
    public void ThroughSharedMemory_OnceTheGraphicsDeviceIsMadeAnew_ItsFramesComeInANewSurface()
    {
        MakeUniverse(FrameSharing.HostMemory);
        Assert.That(SurfaceWithin(Patience), Is.Not.Null, "a surface on the first device");
        DropSurfacesGiven();

        MakeDeviceAnew();
        var again = SurfaceWithin(Patience);
        Assert.That(again, Is.Not.Null, "a surface on the new device");
        using var reader = new HostFrameReader(again.ToDescriptor());

        Assert.Multiple(() =>
        {
            Assert.That(FrameWithin(reader, Patience), Is.GreaterThan(0ul), "a frame of the new device lands in it");
            Assert.That(_output.SharingFailure, Is.Null);
        });
    }

    // The same through the GPU's own handles, given to the viewer's process - here this one.
    [Test]
    public void ThroughGpuHandles_OnceTheGraphicsDeviceIsMadeAnew_ANewSurfaceComes()
    {
        Assume.That(OperatingSystem.IsWindows(), "GPU handles go to another process on Windows only, for now");
        MakeUniverse(FrameSharing.GpuHandles);
        Assume.That(SharedSurface.CanExport(_devices.ResourceLoaderDevice), "the device exports no surface");
        var first = SurfaceWithin(Patience);
        Assert.That(first, Is.Not.Null, "a surface on the first device");
        first.CloseHandles();
        DropSurfacesGiven();

        MakeDeviceAnew();
        var again = SurfaceWithin(Patience);
        again?.CloseHandles();

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.Not.Null, "a surface on the new device");
            Assert.That(again?.Buffers.All(buffer => buffer.MemoryHandle != 0), Is.True, "handles in the viewer");
            Assert.That(_output.SharingFailure, Is.Null);
        });
    }

    private void MakeDeviceAnew()
    {
        _devices.MainGraphicsDevice.ReportLost();
        _devices.ChangeOrCreateMainDevice("RemoteUniverseOutputTests", true);
    }

    private RemoteSurface SurfaceWithin(TimeSpan most)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < most)
        {
            RunFrame();
            if (_viewer.Surfaces.TryTake(out var surface))
                return surface;
        }

        return null;
    }

    private ulong FrameWithin(HostFrameReader reader, TimeSpan most)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < most)
        {
            RunFrame();
            if (reader.TryTakeNewest(0, Size, Size, out _, out var frame))
                return frame;
        }

        return 0;
    }

    private void DropSurfacesGiven()
    {
        while (_viewer.Surfaces.TryTake(out var surface))
            surface.CloseHandles();
    }

    private void MakeUniverse(FrameSharing sharing)
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var platform = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(platform);
        registry.RegisterInstance<IWindowingPlatform>(platform);
        _devices = new GraphicsDeviceService(false, GraphicsSettings.CreateDefault());
        IGraphicsDeviceService devices = _devices;
        devices.CreateMainDevice("RemoteUniverseOutputTests");
        _universe = new Universe(UniverseMode.Slave, false, container, devices);
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _viewer = new WatchingViewer();
        var launch = new UniverseLaunch { Width = Size, Height = Size, FrameSharing = sharing };
        _output = new RemoteUniverseOutput(_universe.Satellites.Get<IUniverseEventAggregator>(), _viewer,
            Environment.ProcessId, launch);
        _universe.AddOutput(_output);
        RunFrame();
        _universe.CreateRenderService<RenderingService>(_output).AttachProcessor(new ForwardPlusRenderingProcessor());
    }

    private void RunFrame()
    {
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }
}
