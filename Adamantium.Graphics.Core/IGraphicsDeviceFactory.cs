namespace Adamantium.Graphics.Core;

/// <summary>Makes the main devices of one graphics back end.</summary>
public interface IGraphicsDeviceFactory
{
    /// <summary>A main device for <paramref name="settings"/>, named <paramref name="name"/>.</summary>
    IMainGraphicsDevice CreateMainDevice(GraphicsSettings settings, string name, bool enableDebug);
}
