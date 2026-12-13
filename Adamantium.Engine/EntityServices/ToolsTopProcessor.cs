using Adamantium.Core;

namespace Adamantium.Engine.EntityServices;

/// <summary>Last in an output's frame: what tools draw over the scene's controls - the orientation cube, a dragged
/// selection frame. Its <see cref="ToolsOverlayProcessor"/> attaches it and draws through its resources.</summary>
public sealed class ToolsTopProcessor : RenderingProcessor
{
    private readonly ToolsOverlayProcessor overlay;

    internal ToolsTopProcessor(ToolsOverlayProcessor overlay)
    {
        this.overlay = overlay;
    }

    /// <summary>The highest order: after every processor but one of the same order attached later.</summary>
    public override int Order => int.MaxValue;

    public override void Draw(AppTime appTime) => overlay.DrawOnTop();

    // The overlay hands the frame on; nothing is copied out here.
    public override void EndDraw()
    {
    }
}
