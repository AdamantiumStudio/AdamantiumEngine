using Adamantium.ECS;
using Adamantium.Engine.EntityServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Tools;

/// <summary>
/// Outlines what is selected - all of it, round its joint silhouette - together with everything under it, so the part of a model being changed stands apart from
/// the rest; and, in another color, what a click would select under the pointer, the icon it shows by, if any, in a
/// color of its own. Works with whatever tool is in use.
/// </summary>
public class SelectionOutline : ToolsProcessor
{
    public Vector4F Color { get; set; } = Colors.Orange.ToVector4();

    public Vector4F HoverColor { get; set; } = Colors.White.ToVector4();

    /// <summary>The outline of an icon under the pointer: icons are white, and a white band would blur into them.</summary>
    public Vector4F IconHoverColor { get; set; } = Colors.DeepSkyBlue.ToVector4();

    /// <summary>How wide the outline is, in points: pixels at 100% scale.</summary>
    public float Pixels { get; set; } = 2;

    /// <summary>Whether the meshes of <paramref name="entity"/> itself are outlined, when it or what it is under is
    /// selected or under the pointer; every one's are here. A processor derived from it leaves out what its application
    /// does not outline.</summary>
    protected virtual bool IsOutlined(Entity entity) => true;

    // What is selected in the scene the output shows; what the pointer is over only in that scene. None while a game
    // plays it, as the game shows it.
    public override void DrawOverlay(ToolsOverlayProcessor overlay)
    {
        if (overlay.Scene is not { IsPlayed: false } scene)
        {
            return;
        }

        var selection = scene.Selection;
        if (Tools.Hovered is { } hovered && hovered.Scene == scene && !selection.Contains(hovered))
        {
            AddToOutline(overlay, hovered);
            overlay.DrawAddedOutline(HoverColor, Pixels);
            if (Find<EntityIcons>()?.IconOf(hovered) is { } icon)
            {
                overlay.DrawOutlineAlone(icon, IconHoverColor, Pixels);
            }
        }

        foreach (var selected in selection.Items)
        {
            AddToOutline(overlay, selected);
        }

        overlay.DrawAddedOutline(Color, Pixels);
    }

    // What is under root and shown, each asked whether it is outlined, goes straight into the overlay's outline.
    private void AddToOutline(ToolsOverlayProcessor overlay, Entity root) => root.VisitInDepth(current =>
    {
        if (!current.Visible)
        {
            return false;
        }

        if (IsOutlined(current))
        {
            overlay.AddToOutline(current);
        }

        return true;
    });
}
