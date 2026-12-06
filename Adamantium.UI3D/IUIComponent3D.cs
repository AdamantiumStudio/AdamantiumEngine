using Adamantium.ECS;
using Adamantium.Mathematics;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>A control shown in the scene over an entity: what the processor, the containers and copies work with.
/// </summary>
public interface IUIComponent3D : IFundamentalUIComponent
{
    /// <summary>Whether it is shown; a root not enabled shows nothing of its tree.</summary>
    bool IsEnabled { get; set; }

    /// <summary>How far from its entity the root stands, in meters of the world. A root's only.</summary>
    Vector3F Offset { get; set; }

    /// <summary>Whether the root's tree is seen through what stands between it and the camera. A root's only.</summary>
    bool ShowsThroughWalls { get; set; }

    /// <summary>The farthest from the camera the root's tree is shown, in meters; 0 for any distance. A root's only.
    /// </summary>
    float FarthestDistance { get; set; }

    /// <summary>The entity whose root it is; null for a control inside a tree.</summary>
    Entity Owner { get; }

    /// <summary>The controls drawn as its part, in the order they are drawn.</summary>
    IReadOnlyList<IUIComponent3D> VisualChildren { get; }

    /// <summary>The size it asked for when last measured, in pixels.</summary>
    SizeF DesiredSize { get; }

    /// <summary>Where it was last placed on the screen, in pixels.</summary>
    RectangleF Bounds { get; }

    /// <summary>Measures it in <paramref name="availableSize"/>.</summary>
    void Measure(SizeF availableSize, ILayoutContext context);

    /// <summary>Places it and its children in <paramref name="rectangle"/>.</summary>
    void Arrange(RectangleF rectangle);

    /// <summary>Draws it where it was placed, then its visual children over it.</summary>
    void Render(IDrawingContext context);

    /// <summary>Lets it and its tree go of what they keep to be measured and drawn, on the thread that draws them.
    /// </summary>
    void Release();

    /// <summary>A copy of it and of its tree.</summary>
    IUIComponent3D CloneTree();
}
