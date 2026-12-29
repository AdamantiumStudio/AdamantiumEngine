namespace Adamantium.Multiverse;

/// <summary>The graphics back ends, for <see cref="GraphicsDeviceFactoryBuilder.WithBackend"/>.</summary>
public enum GraphicsBackendKind
{
    Vulkan,
    Metal,
    WebGpu
}
