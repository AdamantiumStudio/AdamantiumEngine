using Adamantium.Core.DependencyInjection;
using Adamantium.Multiverse.Input;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;

namespace Adamantium.Multiverse;

public static class UniverseBuilder
{
    /// <summary>
    /// Adds what the engine itself needs and the host has not registered. The surfaces and the windows are the host's.
    /// </summary>
    public static void Build(IDependencyContainer container)
    {
        if (!container.IsRegistered<IGraphicsDeviceFactory>())
        {
            container.RegisterSingleton<IGraphicsDeviceFactory, GraphicsDeviceFactory>();
        }

        if (!container.IsRegistered<IGamepadBackend>())
        {
            container.RegisterSingleton<IGamepadBackend, NoGamepadBackend>();
        }
    }
}