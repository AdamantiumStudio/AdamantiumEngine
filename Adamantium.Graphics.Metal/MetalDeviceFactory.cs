using System;
using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>Makes main devices on the graphics card the system prefers.</summary>
internal sealed class MetalDeviceFactory : IGraphicsDeviceFactory
{
    public IMainGraphicsDevice CreateMainDevice(GraphicsSettings settings, string name, bool enableDebug)
    {
        var device = MetalNative.CreateSystemDefaultDevice() ??
                     throw new NotSupportedException("This Mac has no graphics card for Metal.");
        if (!device.SupportsFamily(GPUFamily.Metal4))
        {
            using (device)
            {
                throw new NotSupportedException($"{device.Name} has no Metal 4.");
            }
        }

        return new MetalMainGraphicsDevice(device, settings);
    }
}
