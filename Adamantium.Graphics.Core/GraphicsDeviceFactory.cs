namespace Adamantium.Graphics.Core;

/// <summary>Where a device factory is built from the back ends the application draws with:
/// <c>GraphicsDeviceFactory.Create().WithVulkan().Build()</c>.</summary>
public static class GraphicsDeviceFactory
{
    public static GraphicsDeviceFactoryBuilder Create() => new();
}
