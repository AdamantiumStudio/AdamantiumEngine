using System;
using System.Collections.Generic;
using System.Linq;

namespace Adamantium.Graphics.Core;

/// <summary>Builds the device factory of the first back end, in the order given, that runs on this platform:
/// <c>GraphicsDeviceFactory.Create().WithVulkan().Build()</c>.</summary>
public sealed class GraphicsDeviceFactoryBuilder
{
    private readonly List<IGraphicsBackend> _backends = [];

    /// <summary>Adds <paramref name="backend"/> after those given: it is used when none of them runs here.</summary>
    public GraphicsDeviceFactoryBuilder With(IGraphicsBackend backend)
    {
        ArgumentNullException.ThrowIfNull(backend);
        _backends.Add(backend);
        return this;
    }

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
}
