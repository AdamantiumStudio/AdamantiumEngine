using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Aside work on a device the card has lost: never finished, and nobody waits for it.</summary>
[TestFixture]
public class AsideOnLostDeviceTests
{
    [Test]
    public void WorkOnALostDevice_IsDone()
    {
        var main = MainGraphicsDevice.Create(new GraphicsDeviceFactory(), GpuFixture.Settings(), "LostDevice", false);
        try
        {
            var device = main.CreateRenderDevice();
            // A value past what was submitted: never reached.
            var never = device.SubmitCompute(() => { }) + 1;
            var before = device.IsAsideDone(never);

            main.Observe(Result.ErrorDeviceLost);

            Assert.Multiple(() =>
            {
                Assert.That(before, Is.False);
                Assert.That(device.IsAsideDone(never), Is.True);
            });
        }
        finally
        {
            main.Dispose();
        }
    }
}
