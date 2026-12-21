using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The Vulkan back end, for <c>GraphicsDeviceFactoryBuilder.WithVulkanBackend()</c> in Multiverse.</summary>
public sealed class VulkanBackend : IGraphicsBackend
{
    public string Name => "Vulkan";

    public bool RunsOnThisPlatform =>
        OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    public IGraphicsDeviceFactory CreateDeviceFactory() => new VulkanDeviceFactory();
}
