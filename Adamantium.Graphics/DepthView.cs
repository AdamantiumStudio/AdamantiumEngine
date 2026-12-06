using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

/// <summary>A depth buffer's depth alone, as a shader samples it, through a view of its own: the buffer's view holds the
/// stencil too, and a shader samples one aspect. The image stays the buffer's.</summary>
internal sealed class DepthView : Texture
{
    internal override bool SharesItsImage => true;

    public DepthView(DepthStencilBuffer buffer)
        : base(buffer.GraphicsDevice, buffer.GetImage(), DepthOf(buffer.Description), 0, buffer.Name)
    {
        CreateImageView(Description);
    }

    private static TextureDescription DepthOf(TextureDescription description)
    {
        description.ImageAspect = ImageAspectFlagBits.DepthBit;
        return description;
    }
}
