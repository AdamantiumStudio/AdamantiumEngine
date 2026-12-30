extern alias engine;
using engine::Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Remembers how many frames it asked for last.</summary>
internal sealed class FramesAskedProcessor : ForwardPlusRenderingProcessor
{
    public int Asked { get; set; }

    protected override void AskForFrames(int frames) => Asked = frames;
}
