using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;

namespace Adamantium.Multiverse;

/// <summary>The graphics back end this platform draws with, chosen here so nothing above it names one: Vulkan.</summary>
public static class GraphicsBackend
{
    /// <summary>A factory of the back end's devices, for <see cref="MainGraphicsDevice.Create"/> and the container.</summary>
    public static IGraphicsDeviceFactory CreateDeviceFactory() => new GraphicsDeviceFactory();
}
