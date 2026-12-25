using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Metal;
using Adamantium.Graphics.Vulkan;
using Adamantium.Graphics.WebGpu;

namespace Adamantium.Multiverse;

/// <summary>Builds the device factory of the first back end, in the order given, that runs on this platform:
/// <c>GraphicsDeviceFactory.Create().WithVulkanBackend().Build()</c>.</summary>
public sealed class GraphicsDeviceFactoryBuilder
{
    private readonly List<IGraphicsBackend> _backends = [];

    /// <summary>Adds Vulkan after the back ends already given; <paramref name="configure"/> changes what it asks of the
    /// loader and the device.</summary>
    public GraphicsDeviceFactoryBuilder WithVulkanBackend(Action<VulkanSettings> configure = null)
    {
        var settings = VulkanSettings.CreateDefault();
        configure?.Invoke(settings);
        return With(new VulkanBackend(settings));
    }

    /// <summary>Adds Metal, for a Mac or an iPad with Metal 4, after the back ends already given.</summary>
    public GraphicsDeviceFactoryBuilder WithMetalBackend() => With(new MetalBackend());

    /// <summary>Adds WebGPU, for a browser, after the back ends already given; see <see cref="BuildAsync"/>.</summary>
    public GraphicsDeviceFactoryBuilder WithWebGpuBackend() => With(new WebGpuBackend());

    /// <summary>Adds <paramref name="backend"/>, as it is, after the back ends already given.</summary>
    public GraphicsDeviceFactoryBuilder WithBackend(GraphicsBackendKind backend) => backend switch
    {
        GraphicsBackendKind.Vulkan => WithVulkanBackend(),
        GraphicsBackendKind.Metal => WithMetalBackend(),
        GraphicsBackendKind.WebGpu => WithWebGpuBackend(),
        _ => throw new ArgumentOutOfRangeException(nameof(backend), backend, "No such graphics back end")
    };

    /// <summary>Adds every back end as it is, the preferred first: a platform takes the first that runs on it.</summary>
    public GraphicsDeviceFactoryBuilder WithPlatformBackends() =>
        WithVulkanBackend().WithMetalBackend().WithWebGpuBackend();

    /// <summary>The device factory of the first back end given that runs on this platform. In a browser it makes devices
    /// once its <see cref="IGraphicsDeviceFactory.OpenAsync"/> has ended.</summary>
    public IGraphicsDeviceFactory Build() => FindBackend().CreateDeviceFactory();

    /// <summary>As <see cref="Build"/>, opened already: it makes devices at once in a browser too.</summary>
    public async Task<IGraphicsDeviceFactory> BuildAsync()
    {
        var factory = Build();
        await factory.OpenAsync();
        return factory;
    }

    internal GraphicsDeviceFactoryBuilder With(IGraphicsBackend backend)
    {
        ArgumentNullException.ThrowIfNull(backend);
        _backends.Add(backend);
        return this;
    }

    private IGraphicsBackend FindBackend()
    {
        foreach (var backend in _backends)
        {
            if (backend.RunsOnThisPlatform) return backend;
        }

        if (_backends.Count == 0) throw new NotSupportedException("No graphics back end was given");

        throw new NotSupportedException("None of the graphics back ends given runs on this platform: " +
                                        string.Join(", ", _backends.Select(x => x.Name)));
    }
}
