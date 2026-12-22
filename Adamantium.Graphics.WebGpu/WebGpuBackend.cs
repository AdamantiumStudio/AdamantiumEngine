using System;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The WebGPU back end, for <c>GraphicsDeviceFactoryBuilder.WithWebGpuBackend()</c> in Multiverse.</summary>
public sealed class WebGpuBackend : IGraphicsBackend
{
    public string Name => "WebGPU";

    public bool RunsOnThisPlatform => OperatingSystem.IsBrowser();

    public IGraphicsDeviceFactory CreateDeviceFactory() =>
        throw new NotSupportedException("A browser gives its graphics card later: call BuildAsync().");

    public async Task<IGraphicsDeviceFactory> CreateDeviceFactoryAsync()
    {
        if (!OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException("The WebGPU back end runs in a browser alone.");
        }

        return await WebGpuDeviceFactory.OpenAsync();
    }
}
