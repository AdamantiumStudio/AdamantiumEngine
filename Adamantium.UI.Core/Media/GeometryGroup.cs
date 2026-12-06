using System.Collections.Specialized;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.UI.Core.RoutedEvents;
using Polygon = Adamantium.Mathematics.Triangulation.Polygon;

namespace Adamantium.UI.Core.Media;

public class GeometryGroup : Geometry, IContainer
{
    private Rect bounds;
    
    public static readonly AdamantiumProperty ChildrenProperty =
        AdamantiumProperty.Register(nameof(Children), typeof(GeometryCollection), typeof(GeometryGroup),
            new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, PropertyChangedCallback));
    
    public static readonly AdamantiumProperty FillRuleProperty = AdamantiumProperty.Register(nameof(FillRule),
        typeof(FillRule), typeof(GeometryGroup),
        new PropertyMetadata(FillRule.EvenOdd, PropertyMetadataOptions.AffectsRender));

    private static void PropertyChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is GeometryGroup group)
        {
            if (e.OldValue is GeometryCollection oldGroup)
            {
                oldGroup.CollectionChanged -= group.ChildrenOnCollectionChanged;
            }

            if (e.NewValue is GeometryCollection newCollection)
            {
                newCollection.CollectionChanged += group.ChildrenOnCollectionChanged;
            }

            group.WatchChildren();
            group.InvalidateGeometry();
        }
    }

    private readonly List<Geometry> _watched = [];

    private void WatchChildren()
    {
        foreach (var child in _watched)
        {
            child.ComponentUpdated -= ChildOnComponentUpdated;
        }

        _watched.Clear();
        foreach (var child in Children ?? [])
        {
            if (child == null) continue;
            child.ComponentUpdated += ChildOnComponentUpdated;
            _watched.Add(child);
        }
    }

    private void ChildOnComponentUpdated(object sender, ComponentUpdatedEventArgs e)
    {
        if (RefusesChange)
        {
            return;
        }

        InvalidateGeometry();
        RaiseComponentUpdated();
    }

    public GeometryGroup()
    {
        Children = new GeometryCollection();
    }

    public FillRule FillRule
    {
        get => GetValue<FillRule>(FillRuleProperty);
        set => SetValue(FillRuleProperty, value);
    }

    protected internal override FillRule CurveFillRule => FillRule;

    // Each child's curves as it makes them, its own transform applied; the group's goes over them all.
    private protected override bool AppendCurves(Curves.PathCurveBuilder builder)
    {
        foreach (var child in Children)
        {
            builder.Append(child.CurvesForDrawing);
        }

        return true;
    }

    private void ChildrenOnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        WatchChildren();
        InvalidateGeometry();
    }

    [Content]
    public GeometryCollection Children
    {
        get => GetValue<GeometryCollection>(ChildrenProperty);
        set => SetValue(ChildrenProperty, value);
    }

    public override Rect Bounds => bounds;

    /// <summary>Its children's filled figures together, under the group's <see cref="FillRule"/>, with its
    /// <see cref="Geometry.Transform"/>.</summary>
    internal override (List<Vector2<double>[]> Rings, FillRule Rule) Area()
    {
        var rings = new List<Vector2<double>[]>();
        foreach (var child in Children ?? [])
        {
            foreach (var ring in child.Area().Rings)
            {
                var points = (Vector2<double>[])ring.Clone();
                if (Transform is { } transform)
                {
                    Vector2<double>.TransformCoordinate(points, transform.Matrix, points);
                }

                rings.Add(points);
            }
        }

        return (rings, FillRule);
    }

    protected override Geometry CloneCore()
    {
        var children = new GeometryCollection();
        foreach (var child in Children ?? [])
        {
            children.Add(child?.Clone());
        }

        return new GeometryGroup { Children = children, FillRule = FillRule };
    }

    public override void RecalculateBounds()
    {
        var points = new List<Vector2<double>>();
        
        foreach (var child in Children)
        {
            if (child is CombinedGeometry { IsProcessed: false } combined)
            {
                combined.RecalculateBounds();
            }
            
            child.ProcessGeometry(GeometryType.Outlined);
            foreach (var meshContour in child.Mesh.Contours)
            {
                points.AddRange(meshContour.Points);
            }
        }
        
        // Where it is drawn: under its own transform, as its mesh is.
        var placed = points.ToArray();
        if (Transform is { } transform)
        {
            Vector2<double>.TransformCoordinate(placed, transform.Matrix, placed);
        }

        bounds = Rect.FromPoints(placed);
    }

    protected internal override void ProcessGeometryCore(GeometryType geometryType)
    {
        Mesh.Clear();
        if (Children.Count == 0) return;

        var polygon = new Polygon(FillRule);

        if (FillRule == FillRule.EvenOdd)
        {
            foreach (var child in Children)
            {
                child.ProcessGeometry(GeometryType.Outlined);
            
                foreach (var meshContour in child.Mesh.Contours)
                {
                    if (meshContour.IsGeometryClosed) polygon.AddContour(meshContour);
                    Mesh.AddContour(meshContour.Points, meshContour.IsGeometryClosed);
                }
            }
        }
        else
        {
            foreach (var child in Children)
            {
                child.ProcessGeometry(GeometryType.Outlined);

                var newContainer = true;
            
                foreach (var meshContour in child.Mesh.Contours)
                {
                    if (meshContour.IsGeometryClosed)
                    {
                        polygon.AddContour(meshContour, newContainer);
                        newContainer = false;
                    }
                    Mesh.AddContour(meshContour.Points, meshContour.IsGeometryClosed);
                }
            }
        }

        if (geometryType == GeometryType.Outlined) return;

        var points = polygon.FillIndirect();
        Mesh.SetPoints(points);
    }

    public void AddOrSetChildComponent(object component)
    {
        if (component is Geometry geometry)
        {
            Children.Add(geometry);
        }
    }

    public void RemoveAllChildComponents()
    {
        Children.Clear();
    }
}