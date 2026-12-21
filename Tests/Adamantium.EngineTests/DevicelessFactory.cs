using System;
using Adamantium.Graphics.Core;

namespace Adamantium.EngineTests;

/// <summary>A device factory for tests that never create a device.</summary>
internal sealed class DevicelessFactory : IGraphicsDeviceFactory
{
    public IMainGraphicsDevice CreateMainDevice(GraphicsSettings settings, string name, bool enableDebug) =>
        throw new NotSupportedException();
}
