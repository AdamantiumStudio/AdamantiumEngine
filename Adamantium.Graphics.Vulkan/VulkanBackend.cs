using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The Vulkan back end, for <c>GraphicsDeviceFactoryBuilder.WithVulkanBackend()</c> in Multiverse.</summary>
public sealed class VulkanBackend : IGraphicsBackend
{
    private readonly VulkanSettings _settings;

    public VulkanBackend(VulkanSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    public string Name => "Vulkan";

    public bool RunsOnThisPlatform =>
        OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    public IGraphicsDeviceFactory CreateDeviceFactory() => new VulkanDeviceFactory(_settings);
}
