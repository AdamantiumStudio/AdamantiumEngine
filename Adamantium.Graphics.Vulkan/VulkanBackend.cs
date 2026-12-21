using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Vulkan;

internal sealed class VulkanBackend : IGraphicsBackend
{
    public string Name => "Vulkan";

    public bool RunsOnThisPlatform =>
        OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    public IGraphicsDeviceFactory CreateDeviceFactory() => new VulkanDeviceFactory();
}
