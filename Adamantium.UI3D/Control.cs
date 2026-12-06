using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>What is shown in the scene over its entity: turned to the camera and as big on the screen however far it is,
/// hidden behind what stands between it and the camera. The controls of one entity stand one above another, in the order
/// the entity has them, the lowest over the entity's point moved by the first one's <see cref="Offset"/>.</summary>
[ViewModel]
public abstract partial class Control : ActivatableComponent
{
    protected Control()
    {
        IsEnabled = true;
    }

    /// <summary>How far from its entity the controls of the entity stand, in meters of the world, along the world's axes;
    /// the first control's only. They are hidden by what is nearer than that point, the entity's own mesh too: lift them
    /// clear of it - up is -Y.</summary>
    [Bindable]
    public partial Vector3F Offset { get; set; }

    /// <summary>Whether the controls of the entity are seen through what stands between them and the camera; the first
    /// control's only.</summary>
    [Bindable]
    public partial bool ShowsThroughWalls { get; set; }

    /// <summary>The farthest from the camera the controls of the entity are shown, in meters; 0 for any distance; the
    /// first control's only.</summary>
    [Bindable]
    public partial float FarthestDistance { get; set; }

    /// <summary>How it looks; null for <see cref="UI3D.Style.Default"/>. Not kept in the scene's file.</summary>
    [Bindable]
    public partial Style Style { get; set; }

    /// <summary>The style it is drawn with.</summary>
    public Style ShownStyle => Style ?? Style.Default;
}
