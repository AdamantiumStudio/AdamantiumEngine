using System;
using System.Collections.Generic;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A universe that stops: its last frame may still be drawn by the card.</summary>
[TestFixture]
public class UniverseStopTests
{
    private readonly List<string> calls = [];

    // Its services let their buffers and textures go as they hear of it: read by a frame then, they reset the card.
    [Test]
    public void TheCardIsWaitedFor_BeforeTheServicesLetGo()
    {
        calls.Clear();
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        registry.RegisterInstance<IGamepadBackend>(new FakeGamepadBackend());
        registry.RegisterInstance<IGraphicsDeviceFactory>(new DevicelessFactory());
        var card = new NoDeviceGraphicsService { MainGraphicsDevice = new WaitedMainDevice(OnWait) };
        var universe = new Universe(UniverseMode.Slave, false, container, card);
        universe.ShuttingDown += OnShuttingDown;

        universe.ShutDown();
        universe.ShuttingDown -= OnShuttingDown;

        Assert.That(calls, Is.Not.Empty);
        Assert.That(calls[0], Is.EqualTo("wait"));
        Assert.That(calls, Does.Contain("services let go"));
    }

    private void OnWait() => calls.Add("wait");

    private void OnShuttingDown(object sender, EventArgs e) => calls.Add("services let go");
}
