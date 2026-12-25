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

    public bool RunsOnThisPlatform => IsPlatformSupported;

    // Not virtual, so that trimming sees it is false in a browser and leaves most of the bindings out.
    private static bool IsPlatformSupported =>
        OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    public IGraphicsDeviceFactory CreateDeviceFactory() => IsPlatformSupported
        ? new VulkanDeviceFactory(_settings)
        : throw new PlatformNotSupportedException("The Vulkan back end needs Windows, Linux or macOS.");
}
