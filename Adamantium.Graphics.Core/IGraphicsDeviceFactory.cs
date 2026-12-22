using System.Threading.Tasks;

namespace Adamantium.Graphics.Core;

/// <summary>Makes the main devices of one graphics back end.</summary>
public interface IGraphicsDeviceFactory
{
    /// <summary>Ends once the platform has given what main devices are made of: at once, but in a browser, which gives
    /// its graphics card later and makes no main device before.</summary>
    Task OpenAsync() => Task.CompletedTask;

    /// <summary>A main device for <paramref name="settings"/>, named <paramref name="name"/>.</summary>
    IMainGraphicsDevice CreateMainDevice(GraphicsSettings settings, string name, bool enableDebug);
}
