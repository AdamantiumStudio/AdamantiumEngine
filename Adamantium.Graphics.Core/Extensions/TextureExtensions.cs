namespace Adamantium.Graphics.Core.Extensions;

public static class TextureExtensions
{
    public static void TransitionImageLayout(this ITexture texture, TextureLayout newLayout)
    {
        texture.Implementation.TransitionLayout(newLayout);
    }
}
