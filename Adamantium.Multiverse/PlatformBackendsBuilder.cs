using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;

namespace Adamantium.Multiverse;

/// <summary>Gives a device factory builder the back ends this platform draws with when the application names none:
/// Vulkan everywhere for now.</summary>
public static class PlatformBackendsBuilder
{
    /// <summary>Adds this platform's back ends, in the order it prefers them, after those already given.</summary>
    public static GraphicsDeviceFactoryBuilder WithPlatformBackends(this GraphicsDeviceFactoryBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithVulkan();
    }
}
