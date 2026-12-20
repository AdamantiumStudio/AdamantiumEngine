using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics;

/// <summary>One mip level of a texture's image as a texture of its own, read by shaders; a cube's level is an array of faces.</summary>
internal sealed class LevelTexture : Texture
{
    internal override bool SharesItsImage => true;

    public LevelTexture(Texture image, uint level)
        : base(image.GraphicsDevice, LevelDescription(image.Description, level), 0,
            view => image.Implementation.CreateLevelView(view, level), image.Name)
    {
    }

    private static TextureDescription LevelDescription(TextureDescription description, uint level)
    {
        description.Width = Math.Max(1u, description.Width >> (int)level);
        description.Height = Math.Max(1u, description.Height >> (int)level);
        description.MipLevels = 1;
        description.DesiredImageLayout = TextureLayout.ShaderRead;
        if (description.Dimension == TextureDimension.TextureCube)
        {
            description.Dimension = TextureDimension.Texture2D;
        }

        return description;
    }
}
