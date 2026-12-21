using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Vulkan;

internal sealed class VulkanDeviceFactory : IGraphicsDeviceFactory
{
    public IMainGraphicsDevice CreateMainDevice(GraphicsSettings settings, string name, bool enableDebug)
    {
        return VulkanMainGraphicsDevice.Create(settings, name, enableDebug);
    }
}
