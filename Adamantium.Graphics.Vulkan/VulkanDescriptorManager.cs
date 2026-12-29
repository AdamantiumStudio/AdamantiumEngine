using Adamantium.Core;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The descriptor heap or the descriptor sets of one Vulkan device, shared by its render devices.</summary>
internal abstract class VulkanDescriptorManager : DisposableObject, IDescriptorManager
{
    public abstract uint FallbackTextureIndex { get; }

    public abstract uint TextureIndex(ITexture texture);

    /// <summary>Binds what every draw on <paramref name="device"/>'s command buffer reads: the heaps; nothing for
    /// sets.</summary>
    public abstract void BindTo(VulkanGraphicsDevice device);
}
