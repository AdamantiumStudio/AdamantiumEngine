using Adamantium.Graphics.Core;

namespace Adamantium.Graphics;

/// <summary>A shader <see cref="VulkanGraphicsDevice.CreateShader"/> made; the device keeps its shader object.</summary>
internal sealed class VulkanShader : IShader
{
    internal VulkanShader(ShaderStages stage)
    {
        Stage = stage;
    }

    public ShaderStages Stage { get; }
}
