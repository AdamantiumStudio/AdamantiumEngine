using System.Threading.Tasks;

namespace Adamantium.Graphics.Core;

/// <summary>A graphics back end the application can draw with, such as Vulkan, WebGPU or Metal.</summary>
public interface IGraphicsBackend
{
    string Name { get; }

    bool RunsOnThisPlatform { get; }

    /// <summary>A factory of the back end's devices; one that can only be waited for, as a browser's, throws.</summary>
    IGraphicsDeviceFactory CreateDeviceFactory();

    /// <summary>A factory of the back end's devices, once the platform has given what it makes them of.</summary>
    Task<IGraphicsDeviceFactory> CreateDeviceFactoryAsync() => Task.FromResult(CreateDeviceFactory());
}
