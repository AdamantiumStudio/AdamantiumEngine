using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Metal;

/// <summary>The Metal 4 back end, for <c>GraphicsDeviceFactoryBuilder.WithMetalBackend()</c> in Multiverse.</summary>
public sealed class MetalBackend : IGraphicsBackend
{
    // The first macOS and iOS with Metal 4.
    private const int FirstVersion = 26;

    public string Name => "Metal";

    public bool RunsOnThisPlatform =>
        (OperatingSystem.IsMacOSVersionAtLeast(FirstVersion) || OperatingSystem.IsIOSVersionAtLeast(FirstVersion)) &&
        MetalDeviceFactory.HasCard();

    public IGraphicsDeviceFactory CreateDeviceFactory() => RunsOnThisPlatform
        ? new MetalDeviceFactory()
        : throw new PlatformNotSupportedException(
            $"The Metal back end needs macOS or iOS {FirstVersion} or later and a graphics card with Metal 4.");
}
