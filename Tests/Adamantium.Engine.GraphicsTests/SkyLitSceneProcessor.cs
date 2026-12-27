extern alias engine;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Rendering;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A scene's processor whose sky is the one it is given.</summary>
internal sealed class SkyLitSceneProcessor(SkyLight sky) : ForwardPlusRenderingProcessor
{
    protected override SkyLight SkyLight => sky;
}
