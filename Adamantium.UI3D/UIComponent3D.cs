using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI3D;

/// <summary>A control shown in the scene over an entity, standing on the UI's base: its properties, styles, bindings,
/// resources and <c>DataContext</c> are the UI's. A tree of them stays within one entity: its root is a component of the
/// entity, the rest are its visual and logical children - several things over one entity go in a container. The root is
/// turned to the camera, as big on the screen however far it is, and hidden behind what stands between it and the
/// camera. Each control measures itself (<see cref="MeasureOverride"/>), takes the room it is given
/// (<see cref="ArrangeOverride"/>) and draws itself (<see cref="OnRender"/>), in pixels of the screen; sizes are given in
/// points.</summary>
public abstract class UIComponent3D : FundamentalUIComponent, IUIComponent3D, IEntityOwner, ICloneableComponent
{
    public static readonly AdamantiumProperty IsEnabledProperty = AdamantiumProperty.Register(nameof(IsEnabled),
        typeof(bool), typeof(UIComponent3D), new PropertyMetadata(true));

    public static readonly AdamantiumProperty OffsetProperty = AdamantiumProperty.Register(nameof(Offset),
        typeof(Vector3F), typeof(UIComponent3D), new PropertyMetadata(Vector3F.Zero));

    public static readonly AdamantiumProperty ShowsThroughWallsProperty = AdamantiumProperty.Register(
        nameof(ShowsThroughWalls), typeof(bool), typeof(UIComponent3D), new PropertyMetadata(false));

    public static readonly AdamantiumProperty FarthestDistanceProperty = AdamantiumProperty.Register(
        nameof(FarthestDistance), typeof(float), typeof(UIComponent3D), new PropertyMetadata(0f));

    public static readonly AdamantiumProperty WidthProperty = AdamantiumProperty.Register(nameof(Width),
        typeof(float), typeof(UIComponent3D), new PropertyMetadata(float.NaN));

    public static readonly AdamantiumProperty HeightProperty = AdamantiumProperty.Register(nameof(Height),
        typeof(float), typeof(UIComponent3D), new PropertyMetadata(float.NaN));

    public static readonly AdamantiumProperty HorizontalAlignmentProperty = AdamantiumProperty.Register(
        nameof(HorizontalAlignment), typeof(HorizontalAlignment), typeof(UIComponent3D),
        new PropertyMetadata(HorizontalAlignment.Stretch));

    public static readonly AdamantiumProperty VerticalAlignmentProperty = AdamantiumProperty.Register(
        nameof(VerticalAlignment), typeof(VerticalAlignment), typeof(UIComponent3D),
        new PropertyMetadata(VerticalAlignment.Stretch));

    public static readonly AdamantiumProperty FontFamilyProperty = AdamantiumProperty.Register(nameof(FontFamily),
        typeof(string), typeof(UIComponent3D), new PropertyMetadata(null, PropertyMetadataOptions.Inherits));

    public static readonly AdamantiumProperty FontSizeProperty = AdamantiumProperty.Register(nameof(FontSize),
        typeof(float), typeof(UIComponent3D), new PropertyMetadata(14f, PropertyMetadataOptions.Inherits));

    public static readonly AdamantiumProperty ForegroundProperty = AdamantiumProperty.Register(nameof(Foreground),
        typeof(Color), typeof(UIComponent3D), new PropertyMetadata(Colors.White, PropertyMetadataOptions.Inherits));

    private readonly List<IUIComponent3D> _visualChildren = [];
    private Entity _owner;

    /// <summary>Whether it is shown; a root not enabled shows nothing of its tree.</summary>
    public bool IsEnabled
    {
        get => GetValue<bool>(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    /// <summary>How far from its entity the root stands, in meters of the world, along the world's axes: hidden by what
    /// is nearer than that point, the entity's own mesh too - lift it clear of it, up is -Y. A root's only.</summary>
    public Vector3F Offset
    {
        get => GetValue<Vector3F>(OffsetProperty);
        set => SetValue(OffsetProperty, value);
    }

    /// <summary>Whether the root's tree is seen through what stands between it and the camera. A root's only.</summary>
    public bool ShowsThroughWalls
    {
        get => GetValue<bool>(ShowsThroughWallsProperty);
        set => SetValue(ShowsThroughWallsProperty, value);
    }

    /// <summary>The farthest from the camera the root's tree is shown, in meters; 0 for any distance. A root's only.
    /// </summary>
    public float FarthestDistance
    {
        get => GetValue<float>(FarthestDistanceProperty);
        set => SetValue(FarthestDistanceProperty, value);
    }

    /// <summary>Its width in points; not a number for the width it measures.</summary>
    public float Width
    {
        get => GetValue<float>(WidthProperty);
        set => SetValue(WidthProperty, value);
    }

    /// <summary>Its height in points; not a number for the height it measures.</summary>
    public float Height
    {
        get => GetValue<float>(HeightProperty);
        set => SetValue(HeightProperty, value);
    }

    /// <summary>How it stands across the room it is given: at its left, in the middle, at its right, or stretched over
    /// all of it - unless given its own <see cref="Width"/>, when it stands at the left. A root stands so against its
    /// entity's point: to the right of it, centered on it, to the left of it; stretched, centered.</summary>
    public HorizontalAlignment HorizontalAlignment
    {
        get => GetValue<HorizontalAlignment>(HorizontalAlignmentProperty);
        set => SetValue(HorizontalAlignmentProperty, value);
    }

    /// <summary>How it stands down the room it is given: at its top, in the middle, at its bottom, or stretched over all
    /// of it - unless given its own <see cref="Height"/>, when it stands at the top. A root stands so against its
    /// entity's point: below it, centered on it, above it; stretched, above it.</summary>
    public VerticalAlignment VerticalAlignment
    {
        get => GetValue<VerticalAlignment>(VerticalAlignmentProperty);
        set => SetValue(VerticalAlignmentProperty, value);
    }

    /// <summary>The family of its text's font, inherited; null or empty for the system's interface font.</summary>
    public string FontFamily
    {
        get => GetValue<string>(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    /// <summary>How big its text is, in points, inherited.</summary>
    public float FontSize
    {
        get => GetValue<float>(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    /// <summary>The color of its text, inherited.</summary>
    public Color Foreground
    {
        get => GetValue<Color>(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>The entity whose root it is; null for a control inside a tree.</summary>
    public Entity Owner
    {
        get => _owner;
        set
        {
            if (_owner == value)
            {
                return;
            }

            var old = _owner;
            _owner = value;
            OwnerChanged?.Invoke(this, new OwnerChangedEventArgs(old, value));
        }
    }

    public event EventHandler<OwnerChangedEventArgs> OwnerChanged;

    /// <summary>The controls drawn as its part, in the order they are drawn.</summary>
    public IReadOnlyList<IUIComponent3D> VisualChildren => _visualChildren;

    /// <summary>The size it asked for when last measured, in pixels.</summary>
    [System.ComponentModel.Browsable(false)]
    public SizeF DesiredSize { get; private set; }

    /// <summary>Where it was last placed on the screen, in pixels.</summary>
    [System.ComponentModel.Browsable(false)]
    public RectangleF Bounds { get; private set; }

    /// <summary>Measures it in <paramref name="availableSize"/>: <see cref="DesiredSize"/> becomes what
    /// <see cref="MeasureOverride"/> asks for - or its <see cref="Width"/> and <see cref="Height"/> where given - in whole
    /// pixels; nothing when it is not enabled or has nothing to show, which takes no room.</summary>
    public void Measure(SizeF availableSize, ILayoutContext context)
    {
        var desired = IsEnabled ? MeasureOverride(availableSize, context) : default;
        if (desired.Width <= 0 || desired.Height <= 0)
        {
            // Nothing to show - not enabled, no text, no number, no picture yet: no room, whatever size it is given.
            DesiredSize = default;
            return;
        }

        var width = float.IsNaN(Width) ? desired.Width : Width * context.Scale;
        var height = float.IsNaN(Height) ? desired.Height : Height * context.Scale;
        DesiredSize = new SizeF(WholePixels(width), WholePixels(height));
    }

    /// <summary>Places it in <paramref name="slot"/> - the room its parent gives it - by its alignment and its
    /// <see cref="DesiredSize"/>: <see cref="Bounds"/> becomes where it stands, its children placed in it by
    /// <see cref="ArrangeOverride"/>, then the size that takes. On whole pixels.</summary>
    public void Arrange(RectangleF slot)
    {
        var desired = DesiredSize;
        var horizontal = HorizontalAlignment;
        var vertical = VerticalAlignment;
        // A size of its own is kept, even past the slot; only stretching without one takes the slot's.
        var width = horizontal == HorizontalAlignment.Stretch && float.IsNaN(Width) ? slot.Width : desired.Width;
        var height = vertical == VerticalAlignment.Stretch && float.IsNaN(Height) ? slot.Height : desired.Height;

        // Stretch anchors at the start, like Left, as in 2D: what does not fill the slot stays at its origin.
        var x = horizontal switch
        {
            HorizontalAlignment.Center => MathF.Round(slot.X + (slot.Width - width) / 2),
            HorizontalAlignment.Right => slot.Right - width,
            _ => slot.X,
        };
        var y = vertical switch
        {
            VerticalAlignment.Center => MathF.Round(slot.Y + (slot.Height - height) / 2),
            VerticalAlignment.Bottom => slot.Bottom - height,
            _ => slot.Y,
        };
        Bounds = new RectangleF(x, y, width, height);
        var size = ArrangeOverride(new SizeF(width, height));
        Bounds = new RectangleF(x, y, size.Width, size.Height);
    }

    /// <summary>Draws it where it was placed, then its visual children over it.</summary>
    public void Render(IDrawingContext context)
    {
        if (!IsEnabled)
        {
            return;
        }

        OnRender(context);
        foreach (var child in _visualChildren)
        {
            child.Render(context);
        }
    }

    /// <summary>Lets it and its tree go of what they keep to be measured and drawn - a text's layout - when it is no
    /// longer shown: called on the thread that draws it.</summary>
    public void Release()
    {
        OnRelease();
        foreach (var child in _visualChildren)
        {
            child.Release();
        }
    }

    /// <summary>Makes <paramref name="child"/> its visual and logical child at <paramref name="index"/> - the end for -1:
    /// drawn as its part in that order, inheriting its values.</summary>
    protected void AddVisualChild(IUIComponent3D child, int index = -1)
    {
        _visualChildren.Insert(index < 0 || index > _visualChildren.Count ? _visualChildren.Count : index, child);
        AddLogicalChild(child);
        NoteChanged();
    }

    /// <summary>Takes <paramref name="child"/> out of its children.</summary>
    protected void RemoveVisualChild(IUIComponent3D child)
    {
        if (_visualChildren.Remove(child))
        {
            RemoveLogicalChild(child);
            NoteChanged();
        }
    }

    /// <summary>Moves a visual child from <paramref name="from"/> to <paramref name="to"/>, the order it is drawn in, as
    /// its parent's children moved: still its child.</summary>
    protected void MoveVisualChild(int from, int to)
    {
        var child = _visualChildren[from];
        _visualChildren.RemoveAt(from);
        _visualChildren.Insert(to, child);
        NoteChanged();
    }

    // A value of a control is a change of the entity whose tree it is in: the entity's scene and world are told, so a
    // universe drawn on demand draws the frame.
    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        NoteChanged();
    }

    private void NoteChanged()
    {
        IFundamentalUIComponent at = this;
        while (at is IUIComponent3D control)
        {
            if (control.Owner is { } owner)
            {
                owner.NoteChanged();
                return;
            }

            at = control.LogicalParent;
        }
    }

    public virtual IComponent Clone() => (IComponent)Activator.CreateInstance(GetType());

    /// <summary>Gives <paramref name="clone"/> its local values - a control among them, as <c>Border3D.Child</c>, copied
    /// with its tree - and, in a container, copies of its children.</summary>
    public virtual void CloneValues(IComponent clone)
    {
        if (clone is not IUIComponent3D copy)
        {
            return;
        }

        foreach (var property in AdamantiumPropertyMap.GetRegistered(GetType()))
        {
            if (property.ReadOnly || GetValueSource(property) != ValuePriority.Local)
            {
                continue;
            }

            var value = GetValue(property);
            copy.SetValue(property, value is IUIComponent3D control ? control.CloneTree() : value);
        }
    }

    public void CloneReferences(IComponent clone, IReadOnlyDictionary<Entity, Entity> copies)
    {
    }

    /// <summary>A copy of it and of its tree.</summary>
    public IUIComponent3D CloneTree()
    {
        var copy = Clone();
        CloneValues(copy);
        return copy as IUIComponent3D;
    }

    /// <summary>The size it needs, in pixels; nothing by default.</summary>
    protected virtual SizeF MeasureOverride(SizeF availableSize, ILayoutContext context) => default;

    /// <summary>Places its children within <see cref="Bounds"/>, which is where it stands now; the size it takes of
    /// <paramref name="finalSize"/>, all of it by default.</summary>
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

    /// <summary>A size in points as whole pixels.</summary>
    protected static float Pixels(float points, float scale) => MathF.Round(points * scale);

    /// <summary>A padding in points as whole pixels.</summary>
    protected static Thickness Pixels(Thickness points, float scale) => new(
        MathF.Round((float)points.Left * scale), MathF.Round((float)points.Top * scale),
        MathF.Round((float)points.Right * scale), MathF.Round((float)points.Bottom * scale));

    private static float WholePixels(float size) => float.IsFinite(size) && size > 0 ? MathF.Ceiling(size) : 0;
}
