using Adamantium.Graphics.VisualEffects;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>A component's visual effect, the point of the world it is reckoned from, so it keeps its precision far from
/// the world's origin, and where its entity stood from that point at the last step.</summary>
internal sealed class PlacedVisualEffect(IVisualEffect effect, WorldPosition anchor)
{
    public IVisualEffect Effect { get; } = effect;

    public WorldPosition Anchor { get; } = anchor;

    public Matrix4x4F Place { get; set; } = Matrix4x4F.Identity;
}
