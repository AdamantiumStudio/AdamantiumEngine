using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>Gives a device factory builder the Vulkan back end: <c>builder.WithVulkan()</c>.</summary>
public static class VulkanBackendBuilder
{
    /// <summary>Adds Vulkan after the back ends <paramref name="builder"/> has already been given.</summary>
    public static GraphicsDeviceFactoryBuilder WithVulkan(this GraphicsDeviceFactoryBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.With(new VulkanBackend());
    }
}
