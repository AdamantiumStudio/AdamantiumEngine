using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>What an application asks of Vulkan reaches the instance its device is made on.</summary>
[TestFixture]
public class VulkanSettingsTests
{
    [Test]
    public void AnInstanceExtensionTheLoaderLacks_IsNamedInTheRefusal()
    {
        const string missing = "VK_ADAMANTIUM_no_such_extension";
        var settings = VulkanSettings.CreateDefault();
        settings.InstanceExtensions.Add(missing);
        var factory = new VulkanBackend(settings).CreateDeviceFactory();

        var error = Assert.Throws<ExtensionNotSupportedException>(() =>
            factory.CreateMainDevice(GraphicsSettings.CreateDefault(), "MissingExtension", false));

        Assert.That(error.Message, Does.Contain(missing));

        // What was half made is collected later, and must not take the process with it.
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    [Test]
    public void ABackEnd_WithoutSettings_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => _ = new VulkanBackend(null));
    }
}
