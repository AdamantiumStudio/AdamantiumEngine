extern alias engine;
using Adamantium.ECS;
using Adamantium.Mathematics;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Tools;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A tool that outlines one entity, selected or not.</summary>
internal sealed class OutlineOfOne(Entity outlined, Vector4F color) : ToolsProcessor
{
    public override void DrawOverlay(ToolsOverlayProcessor overlay) => overlay.DrawOutline(outlined, color, 2);
}
