using System;
using System.Diagnostics;
using System.Threading;
using Adamantium.Core.DependencyInjection;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A universe on a loop of its own runs no more frames a second than its limit.</summary>
[TestFixture]
public class FrameLimitTests
{
    private Universe universe;
    private int frames;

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
        universe.FrameFinished += OnFrameFinished;
    }

    [TearDown]
    public void Stop()
    {
        universe.ShutDown();
        universe.FrameFinished -= OnFrameFinished;
    }

    [Test]
    public void ALimit_HoldsTheFrames_AndZeroLetsThemGo()
    {
        universe.FrameLimit = 20;
        universe.StartHostedLoop();
        Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref frames) > 0, TimeSpan.FromSeconds(5)), "the first frame");

        Assert.That(FramesInASecond(), Is.InRange(10, 21));

        universe.FrameLimit = 0;
        Assert.That(FramesInASecond(), Is.GreaterThan(25));
    }

    private double FramesInASecond()
    {
        var before = Volatile.Read(ref frames);
        var since = Stopwatch.GetTimestamp();
        Thread.Sleep(1000);
        return (Volatile.Read(ref frames) - before) / Stopwatch.GetElapsedTime(since).TotalSeconds;
    }

    private void OnFrameFinished(object sender, EventArgs e) => Interlocked.Increment(ref frames);
}
