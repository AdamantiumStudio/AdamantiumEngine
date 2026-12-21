using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Vulkan;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>The device makes each presenter of a kind it can do.</summary>
[TestFixture]
public class PresenterCreationTests
{
    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void AHeadlessPresenterIsAWindowLessSwapchainWhereTheInstanceHasOne_ElseARenderTarget()
    {
        var device = GpuFixture.CreateRenderDevice();
        var hasHeadlessSurface =
            device.MainDevice.VulkanInstance.IsExtensionEnabled(Constants.VK_EXT_HEADLESS_SURFACE_EXTENSION_NAME);

        using var presenter =
            device.CreatePresenter(new PresentationParameters(PresenterType.Headless, 64, 64, IntPtr.Zero), "headless");

        Assert.That(presenter, hasHeadlessSurface
            ? Is.InstanceOf<HeadlessPresenter>()
            : Is.InstanceOf<RenderTargetGraphicsPresenter>());
        Assert.That(presenter.RenderTarget, Is.Not.Null);
    }
}
