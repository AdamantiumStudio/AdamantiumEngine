using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;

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

    /// <summary>Adds this platform's back ends as they are, in the order it prefers them: Vulkan everywhere for now.
    /// </summary>
    public GraphicsDeviceFactoryBuilder WithPlatformBackends() => WithVulkanBackend();

    /// <summary>The device factory of the first back end given that runs on this platform.</summary>
    public IGraphicsDeviceFactory Build()
    {
        foreach (var backend in _backends)
        {
            if (backend.RunsOnThisPlatform) return backend.CreateDeviceFactory();
        }

        if (_backends.Count == 0) throw new NotSupportedException("No graphics back end was given");

        throw new NotSupportedException("None of the graphics back ends given runs on this platform: " +
                                        string.Join(", ", _backends.Select(x => x.Name)));
    }

    internal GraphicsDeviceFactoryBuilder With(IGraphicsBackend backend)
    {
        ArgumentNullException.ThrowIfNull(backend);
        _backends.Add(backend);
        return this;
    }
}
