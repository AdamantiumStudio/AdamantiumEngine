using Adamantium.Graphics.Core;

namespace Adamantium.Graphics;

/// <summary>A depth buffer's depth alone, as a shader samples it, through a view of its own: the buffer's view holds the
/// stencil too, and a shader samples one aspect. The image stays the buffer's.</summary>
internal sealed class DepthView : Texture
{
    internal override bool SharesItsImage => true;

    public DepthView(DepthStencilBuffer buffer)
        : base(buffer.GraphicsDevice, DepthOf(buffer.Description), 0, view => buffer.Implementation.CreateView(view),
            buffer.Name)
    {
    }

    private static TextureDescription DepthOf(TextureDescription description)
    {
        description.ImageAspect = TextureAspects.Depth;
        return description;
    }
}
