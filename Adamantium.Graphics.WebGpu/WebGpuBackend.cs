using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The WebGPU back end, for <c>GraphicsDeviceFactoryBuilder.WithWebGpuBackend()</c> in Multiverse.</summary>
public sealed class WebGpuBackend : IGraphicsBackend
{
    public string Name => "WebGPU";

    public bool RunsOnThisPlatform => OperatingSystem.IsBrowser();

    public IGraphicsDeviceFactory CreateDeviceFactory() => OperatingSystem.IsBrowser()
        ? new WebGpuDeviceFactory()
        : throw new PlatformNotSupportedException("The WebGPU back end runs in a browser alone.");
}
