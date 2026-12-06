using Adamantium.Core.Collections;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Panels;
using Adamantium.UI.Core;

namespace Adamantium.UI3D;

/// <summary>Its children one above another or side by side, in the order they are given, centered across: a name over a
/// bar, a row of effects. A child of no size takes no room, nor a gap.</summary>
public class StackPanel3D : UIComponent3D
{
    public static readonly AdamantiumProperty OrientationProperty = AdamantiumProperty.Register(nameof(Orientation),
        typeof(Orientation), typeof(StackPanel3D), new PropertyMetadata(Orientation.Vertical));

    public static readonly AdamantiumProperty SpacingProperty = AdamantiumProperty.Register(nameof(Spacing),
        typeof(float), typeof(StackPanel3D), new PropertyMetadata(0f));

    private float _gap;

    public StackPanel3D()
    {
        Children = new TrackingCollection<IUIComponent3D>();
        Children.CollectionChanged += OnChildrenChanged;
    }

    /// <summary>What it lays out.</summary>
    [Content]
    public TrackingCollection<IUIComponent3D> Children { get; }

    /// <summary>One above another or side by side.</summary>
    public Orientation Orientation
    {
        get => GetValue<Orientation>(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    /// <summary>The room between two children, in points.</summary>
    public float Spacing
    {
        get => GetValue<float>(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context)
    {
        _gap = Pixels(Spacing, context.Scale);
        var vertical = Orientation == Orientation.Vertical;
        float along = 0, across = 0;
        var placed = 0;
        var children = Children;
        for (var index = 0; index < children.Count; index++)
        {
            var child = children[index];
            child.Measure(availableSize, context);
            var size = child.DesiredSize;
            if (size.Width <= 0 || size.Height <= 0)
            {
                continue;
            }

            along += (placed++ > 0 ? _gap : 0) + (vertical ? size.Height : size.Width);
            across = MathF.Max(across, vertical ? size.Width : size.Height);
        }

        return vertical ? new SizeF(across, along) : new SizeF(along, across);
    }

    protected override SizeF ArrangeOverride(SizeF finalSize)
    {
        var bounds = Bounds;
        var vertical = Orientation == Orientation.Vertical;
        var at = vertical ? bounds.Y : bounds.X;
        var placed = 0;
        var children = Children;
        for (var index = 0; index < children.Count; index++)
        {
            var child = children[index];
            var size = child.DesiredSize;
            if (size.Width <= 0 || size.Height <= 0)
            {
                child.Arrange(new RectangleF(bounds.X, bounds.Y, 0, 0));
                continue;
            }

            if (placed++ > 0)
            {
                at += _gap;
            }

            if (vertical)
            {
                child.Arrange(new RectangleF(MathF.Round(bounds.X + (finalSize.Width - size.Width) / 2), at, size.Width,
                    size.Height));
                at += size.Height;
            }
            else
            {
                child.Arrange(new RectangleF(at, MathF.Round(bounds.Y + (finalSize.Height - size.Height) / 2), size.Width,
                    size.Height));
                at += size.Width;
            }
        }

        return finalSize;
    }

    // The children drawn in the order they are given.
    private void OnChildrenChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move)
        {
            MoveVisualChild(e.OldStartingIndex, e.NewStartingIndex);
            return;
        }

        if (e.OldItems != null)
        {
            foreach (IUIComponent3D child in e.OldItems)
            {
                RemoveVisualChild(child);
            }
        }

        if (e.NewItems != null)
        {
            var at = e.NewStartingIndex;
            foreach (IUIComponent3D child in e.NewItems)
            {
                AddVisualChild(child, at < 0 ? -1 : at++);
            }
        }
    }

    // The copies of its children, in their order.
    public override void CloneValues(Adamantium.ECS.Components.IComponent clone)
    {
        base.CloneValues(clone);
        if (clone is not StackPanel3D copy)
        {
            return;
        }

        for (var index = 0; index < Children.Count; index++)
        {
            copy.Children.Add(Children[index].CloneTree());
        }
    }
}
