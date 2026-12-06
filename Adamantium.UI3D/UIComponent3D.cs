using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>What is shown in the scene over its entity: turned to the camera and as big on the screen however far it is,
/// hidden behind what stands between it and the camera. The controls of one entity stand one above another, in the order
/// the entity has them, the lowest over the entity's point moved by the first one's <see cref="Offset"/>. Each control
/// measures itself (<see cref="MeasureOverride"/>), takes the room it is given (<see cref="ArrangeOverride"/>) and draws
/// itself (<see cref="OnRender"/>), in pixels of the screen.</summary>
[ViewModel]
public abstract partial class UIComponent3D : ActivatableComponent
{
    protected UIComponent3D()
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
    [System.ComponentModel.Browsable(false)]
    public Style ShownStyle => Style ?? Style.Default;

    /// <summary>The size it asked for when last measured, in pixels.</summary>
    [System.ComponentModel.Browsable(false)]
    public SizeF DesiredSize { get; private set; }

    /// <summary>Where it was last placed on the screen, in pixels.</summary>
    [System.ComponentModel.Browsable(false)]
    public RectangleF Bounds { get; private set; }

    /// <summary>Measures it in <paramref name="availableSize"/>: <see cref="DesiredSize"/> becomes what
    /// <see cref="MeasureOverride"/> asks for, in whole pixels; nothing along a side it gave no finite size.</summary>
    public void Measure(SizeF availableSize, ILayoutContext context)
    {
        var desired = MeasureOverride(availableSize, context);
        DesiredSize = new SizeF(WholePixels(desired.Width), WholePixels(desired.Height));
    }

    /// <summary>Places it in <paramref name="rectangle"/>: <see cref="Bounds"/> becomes the rectangle's corner with the
    /// size <see cref="ArrangeOverride"/> takes.</summary>
    public void Arrange(RectangleF rectangle)
    {
        var size = ArrangeOverride(new SizeF(rectangle.Width, rectangle.Height));
        Bounds = new RectangleF(rectangle.X, rectangle.Y, size.Width, size.Height);
    }

    /// <summary>Draws it where it was placed.</summary>
    public void Render(IDrawingContext context) => OnRender(context);

    /// <summary>Lets go of what it keeps to be measured and drawn - a text's layout - when it is no longer shown: called
    /// on the thread that draws it.</summary>
    public void Release() => OnRelease();

    /// <summary>The size it needs, in pixels; nothing by default, which takes no room among its entity's controls.
    /// </summary>
    protected virtual SizeF MeasureOverride(SizeF availableSize, ILayoutContext context) => default;

    /// <summary>The size it takes of <paramref name="finalSize"/>; all of it by default.</summary>
    protected virtual SizeF ArrangeOverride(SizeF finalSize) => finalSize;

    /// <summary>Draws it in <see cref="Bounds"/>; nothing by default.</summary>
    protected virtual void OnRender(IDrawingContext context)
    {
    }

    /// <summary>Lets go of what it keeps to be measured and drawn; nothing by default. Measured again, it makes it anew.
    /// </summary>
    protected virtual void OnRelease()
    {
    }

    private static float WholePixels(float size) => float.IsFinite(size) && size > 0 ? MathF.Ceiling(size) : 0;

    /// <summary>A style's size in points as whole pixels.</summary>
    protected static float Pixels(float points, float scale) => MathF.Round(points * scale);
}
