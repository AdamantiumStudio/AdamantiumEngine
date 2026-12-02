using System;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

// Rendering into the layers of a texture's level - every face of a cube at once.
public partial class GraphicsDevice
{
    public void BeginRendering(ITexture target, uint level)
    {
        RefuseWhileIssuingAside(nameof(BeginRendering));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, Math.Max(1u, target.Info.SubresourceRange.LevelCount));
        var attachment = new RenderingAttachmentInfo
        {
            ImageView = target.GetLevelView(level),
            ImageLayout = ImageLayout.ColorAttachmentOptimal,
            LoadOp = AttachmentLoadOp.DontCare,
            StoreOp = AttachmentStoreOp.Store
        };
        BeginRendering(CurrentCommandBuffer, [attachment], null, Math.Max(1u, target.Width >> (int)level),
            Math.Max(1u, target.Height >> (int)level), Math.Max(1u, target.Info.SubresourceRange.LayerCount));
    }
}
