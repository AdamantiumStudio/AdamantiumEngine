using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.MetalTests;

/// <summary>A running service goes over from one back end to the other and back.</summary>
[TestFixture]
public class BackendSwitchTests
{
    [Test]
    public void TheDevicesAreMadeAgain_ThroughTheOtherBackEnd_AndBack()
    {
        // Ignored here where either is missing.
        Cards.OpenMetal().Dispose();
        Cards.OpenVulkan().Dispose();
        var metal = GraphicsDeviceFactory.Create().WithMetalBackend().Build();
        var vulkan = GraphicsDeviceFactory.Create().WithVulkanBackend().Build();

        using var service = new GraphicsDeviceService(vulkan, false, GraphicsSettings.CreateDefault());
        IGraphicsDeviceService devices = service;
        devices.CreateMainDevice("Switch");
        var kinds = new List<Type> { devices.MainGraphicsDevice.GetType() };
        AssertWorks(devices);

        foreach (var factory in new[] { metal, vulkan })
        {
            var before = devices.MainGraphicsDevice;
            var begun = 0;
            devices.DeviceChangeBegin += BeforeTheOldOneGoes;
            devices.GraphicsDeviceFactory = factory;
            devices.ChangeOrCreateMainDevice("Switch", false);
            devices.DeviceChangeBegin -= BeforeTheOldOneGoes;

            Assert.That(begun, Is.EqualTo(1));
            Assert.That(devices.DeviceUpdateNeeded, Is.False);
            kinds.Add(devices.MainGraphicsDevice.GetType());
            AssertWorks(devices);

            // What was made on the old device is let go of here: it has to be there still, and working.
            void BeforeTheOldOneGoes(object sender, EventArgs e)
            {
                begun++;
                Assert.That(devices.MainGraphicsDevice, Is.SameAs(before));
                AssertWorks(devices);
            }
        }

        Assert.That(kinds[1], Is.Not.EqualTo(kinds[0]));
        Assert.That(kinds[2], Is.EqualTo(kinds[0]));
    }

    // Copied to the card and read back: the device works, not only exists.
    private static void AssertWorks(IGraphicsDeviceService devices)
    {
        var values = new uint[16];
        Array.Fill(values, 0xFF3366CCu);
        using var buffer = Buffer.New(devices.ResourceLoaderDevice, sizeof(uint) * 16, BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.ReadFromGpu);
        buffer.SetData(values);
        Assert.That(buffer.GetData<uint>(), Is.EqualTo(values));
    }
}
