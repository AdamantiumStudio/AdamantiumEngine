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
                     throw new NotSupportedException("This device has no graphics card for Metal.");
        if (!device.SupportsFamily(GPUFamily.Metal4))
        {
            using (device)
            {
                throw new NotSupportedException($"{device.Name} has no Metal 4.");
            }
        }

        return new MetalMainGraphicsDevice(device, settings);
    }

    /// <summary>Whether the graphics card the system prefers has Metal 4.</summary>
    public static bool HasCard()
    {
        using var device = MetalNative.CreateSystemDefaultDevice();
        return device != null && device.SupportsFamily(GPUFamily.Metal4);
    }
}
