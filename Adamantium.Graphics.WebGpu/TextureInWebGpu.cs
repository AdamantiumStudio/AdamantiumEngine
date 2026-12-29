using System.Runtime.Versioning;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The WebGPU side of a texture this back end made.</summary>
[SupportedOSPlatform("browser")]
internal static class TextureInWebGpu
{
    extension(ITexture texture)
    {
        public WebGpuTextureImplementation WebGpu => (WebGpuTextureImplementation)texture.Implementation;
    }
}
