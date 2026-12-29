using System;
using System.Threading;
using Adamantium.Core.DependencyInjection;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A universe on a loop of its own tells of the frames that threw, and goes on.</summary>
[TestFixture]
public class FrameFailedTests
{
    private Universe universe;
    private int frames;
    private Exception told;

    [SetUp]
    public void Build()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        registry.RegisterInstance<IGraphicsDeviceFactory>(new DevicelessFactory());
        universe = new Universe(UniverseMode.Slave, false, container, new NoDeviceGraphicsService());
        frames = 0;
        told = null;
        universe.FrameFinished += OnFrameFinished;
        universe.FrameFailed += OnFrameFailed;
    }

    [TearDown]
    public void Stop()
    {
        universe.ShutDown();
        universe.FrameFinished -= OnFrameFinished;
        universe.FrameFailed -= OnFrameFailed;
    }

    [Test]
    public void AFrameThatThrows_IsTold_AndTheLoopGoesOn()
    {
        universe.StartHostedLoop();

        Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref frames) > 1, TimeSpan.FromSeconds(5)), "a second frame");
        Assert.That(told, Is.InstanceOf<InvalidOperationException>());
    }

    private void OnFrameFailed(object sender, Exception e) => Volatile.Write(ref told, e);

    private void OnFrameFinished(object sender, EventArgs e)
    {
        if (Interlocked.Increment(ref frames) == 1)
            throw new InvalidOperationException("The first frame fails.");
    }
}
