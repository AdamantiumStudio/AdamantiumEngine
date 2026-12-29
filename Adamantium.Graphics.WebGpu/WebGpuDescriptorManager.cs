using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.WebGpu;

/// <summary>WebGPU binds each pass its own resources: a shader there has no texture array of no length.</summary>
internal sealed class WebGpuDescriptorManager : IDescriptorManager
{
    public uint FallbackTextureIndex => throw NoArrays();

    public uint TextureIndex(ITexture texture) => throw NoArrays();

    public void Dispose()
    {
    }

    private static NotSupportedException NoArrays() => new("WebGPU has no texture arrays of no length.");
}
