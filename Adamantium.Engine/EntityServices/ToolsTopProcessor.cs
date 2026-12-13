using Adamantium.Core;

namespace Adamantium.Engine.EntityServices;

/// <summary>The last thing in an output's frame: what the tools draw over everything, the scene's controls too, as the
/// orientation cube. Its <see cref="ToolsOverlayProcessor"/> attaches it and draws through its own resources.</summary>
public sealed class ToolsTopProcessor : RenderingProcessor
{
    private readonly ToolsOverlayProcessor overlay;

    internal ToolsTopProcessor(ToolsOverlayProcessor overlay)
    {
        this.overlay = overlay;
    }

    /// <summary>After every other processor of the frame.</summary>
    public override int Order => int.MaxValue;

    public override void Draw(AppTime appTime) => overlay.DrawOnTop();

    // The overlay hands the frame on; nothing is copied out here.
    public override void EndDraw()
    {
    }
}
