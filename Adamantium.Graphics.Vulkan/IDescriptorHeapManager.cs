using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The global descriptor heap (VK_EXT_descriptor_heap): one per logical device, owned by
/// <see cref="IMainGraphicsDevice"/> and shared by its render devices.</summary>
internal interface IDescriptorHeapManager : IDescriptorManager
{
    PhysicalDeviceDescriptorHeapPropertiesEXT DeviceHeapProperties { get; }

    /// <summary>Reserves an aligned byte offset in the global resource heap.</summary>
    uint AllocateResourceOffset(uint descriptorSize, uint alignment);

    /// <summary>Reserves an aligned byte offset in the global sampler heap.</summary>
    uint AllocateSamplerOffset(uint descriptorSize);

    void WriteTexture(uint offset, ITexture texture, DescriptorType type);

    void WriteBuffer(ulong offset, IBuffer buffer, ulong bufferOffset, ulong bufferSize, DescriptorType type);

    void WriteSampler(uint offset, SamplerState samplerState);

    /// <summary>Returns a STABLE heap offset for a texture (bindless): on first use it reserves a slot and writes
    /// the descriptor, then caches and returns that offset. Each unique texture gets its own slot, so binding
    /// texture A then B no longer overwrites a single per-parameter slot (the "last texture wins everywhere" bug).</summary>
    uint GetOrAllocateTextureOffset(ITexture texture, DescriptorType type);

    /// <summary>As <see cref="GetOrAllocateTextureOffset"/>, but for samplers (their own stable slot per sampler).</summary>
    uint GetOrAllocateSamplerOffset(SamplerState samplerState);

    /// <summary>As <see cref="GetOrAllocateTextureOffset"/>, but for a buffer resource (UAV / storage buffer).
    /// Cached by buffer object and assumes whole-buffer binding (offset 0, full size); extend the key to
    /// (buffer, offset, size) if sub-range bindings are ever used.</summary>
    uint GetOrAllocateBufferOffset(IBuffer buffer, DescriptorType type);

    /// <summary>The slot of what a shader samples for a texture parameter nobody bound, of the kind declared.</summary>
    uint GetFallbackTextureOffset(EffectParameterType type, bool isArrayed);

    uint FallbackSamplerOffset { get; }

    /// <summary>The slot of a buffer of zeros a shader reads for a buffer parameter nobody bound - never a buffer in use.
    /// </summary>
    uint FallbackBufferOffset { get; }
}
