namespace Adamantium.Graphics.Core;

/// <summary>A graphics back end the application can draw with, such as Vulkan, WebGPU or Metal.</summary>
public interface IGraphicsBackend
{
    string Name { get; }

    bool RunsOnThisPlatform { get; }

    /// <summary>A factory of the back end's devices, for <see cref="MainGraphicsDevice.Create"/>.</summary>
    IGraphicsDeviceFactory CreateDeviceFactory();
}
