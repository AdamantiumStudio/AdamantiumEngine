using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Metal;

/// <summary>A texture as Metal has it: every texture of a Metal device is made by <see cref="MetalGraphicsDevice"/>.</summary>
internal static class TextureInMetal
{
    extension(ITexture texture)
    {
        public MetalTextureImplementation Metal => (MetalTextureImplementation)texture.Implementation;
    }
}
