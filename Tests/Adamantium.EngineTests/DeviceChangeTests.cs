using System;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The devices made again while the game runs: by another factory, and with what was drawn with on the old
/// ones let go of in time.</summary>
[TestFixture]
public class DeviceChangeTests
{
    [Test]
    public void AnotherFactory_AsksForTheDevicesToBeMadeAgain()
    {
        var service = new GraphicsDeviceService(new DevicelessFactory(), false, GraphicsSettings.CreateDefault())
        {
            DeviceUpdateNeeded = false
        };
        var other = new DevicelessFactory();

        service.GraphicsDeviceFactory = other;

        Assert.Multiple(() =>
        {
            Assert.That(service.GraphicsDeviceFactory, Is.SameAs(other));
            Assert.That(service.DeviceUpdateNeeded, Is.True);
        });
    }

    [Test]
    public void NoFactory_IsRefused_AndTheOneThereStays()
    {
        var factory = new DevicelessFactory();
        var service = new GraphicsDeviceService(factory, false, GraphicsSettings.CreateDefault());

        Assert.Throws<ArgumentNullException>(() => service.GraphicsDeviceFactory = null);
        Assert.That(service.GraphicsDeviceFactory, Is.SameAs(factory));
    }

    [Test]
    public void AProcessor_LetsGoOfItsResources_AsTheDeviceChangeBegins()
    {
        var universe = new TestUniverse();
        var devices = new NoDeviceGraphicsService();
        universe.Satellites.Add<IGraphicsDeviceService>(devices);
        universe.Satellites.Add<IAssetService>(new CountingAssets());
        var rendering = new RenderingService(universe.EntityWorld, new TestOutput());
        var processor = new ReleaseTellingProcessor();
        rendering.AttachProcessor(processor);

        devices.BeginDeviceChange();

        Assert.Multiple(() =>
        {
            Assert.That(processor.Created, Is.EqualTo(1));
            Assert.That(processor.Released, Is.EqualTo(1));
        });
    }
}
