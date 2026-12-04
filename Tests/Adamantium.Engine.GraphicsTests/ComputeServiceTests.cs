using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A compute service's phase: every frame after all services updated, with no output drawing, on a device the
/// service made for itself - let go when its content unloads; an inactive one, or one that is not a compute service,
/// is not computed.</summary>
[TestFixture]
public class ComputeServiceTests
{
    private Universe _universe;
    private EntityWorld _world;

    [SetUp]
    public void MakeUniverse()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService());
        _universe.InitializeUniverse();
        _world = _universe.EntityWorld;
    }

    [TearDown]
    public void ReleaseDevices()
    {
        _universe?.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void AComputeService_IsComputedAfterTheUpdate_OnADeviceOfItsOwn_WithNoOutputDrawing()
    {
        var phases = new List<string>();
        var compute = _world.CreateService<PhaseService>(_world, true, phases);
        var plain = _world.CreateService<PhaseService>(_world, false, new List<string>());
        _world.ServiceManager.OnFrameEnded();
        _world.ServiceManager.Initialize();

        _universe.RunOnce(default);

        var processor = (PhaseProcessor)compute.Processors[0];
        var waited = Stopwatch.StartNew();
        while (!compute.GraphicsDevice.IsAsideDone(processor.Submitted) && waited.Elapsed < TimeSpan.FromSeconds(30))
            Thread.Yield();

        Assert.Multiple(() =>
        {
            Assert.That(phases, Is.EqualTo(new[] { "update", "compute" }));
            Assert.That(compute.GraphicsDevice.IsAsideDone(processor.Submitted), Is.True, "the card finished");
            Assert.That(plain.GraphicsDevice, Is.Null, "a service that is not a compute one makes no device");
            Assert.That(((PhaseProcessor)plain.Processors[0]).Computes, Is.Zero);
        });

        compute.UnloadContent();
        Assert.That(compute.GraphicsDevice, Is.Null, "the device let go with the content");
    }

    [Test]
    public void AnInactiveComputeService_IsNotComputed()
    {
        var phases = new List<string>();
        var compute = _world.CreateService<PhaseService>(_world, true, phases);
        _world.ServiceManager.OnFrameEnded();
        _world.ServiceManager.Initialize();
        compute.IsActive = false;

        _universe.RunOnce(default);

        Assert.That(phases, Is.Empty);
    }
}
