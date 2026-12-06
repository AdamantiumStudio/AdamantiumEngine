using System.Collections.Specialized;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Media;

public class PolylineSegment : PathSegment
{
    public PolylineSegment()
    {
        
    }

    public PolylineSegment(IEnumerable<Vector2<double>> points, bool isStroked)
    {
        Points = new PointsCollection(points);
        IsStroked = isStroked;
    }
    
    public static readonly AdamantiumProperty PointsProperty =
        AdamantiumProperty.Register(nameof(Points), typeof(PointsCollection), typeof(PolylineSegment),
            new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, PointsChangedCallback));

    private static void PointsChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is PolylineSegment segment)
        {
            if (e.OldValue is PointsCollection collection1) collection1.CollectionChanged -= segment.PointsOnCollectionChanged;
            
            if (e.NewValue is PointsCollection collection2) collection2.CollectionChanged += segment.PointsOnCollectionChanged;
        }
    }

    protected virtual void PointsOnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        RaiseComponentUpdated();
    }

    public PointsCollection Points
    {
        get => GetValue<PointsCollection>(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public override PathSegment Clone() => new PolylineSegment { Points = Copied(Points), IsStroked = IsStroked };

    internal override Vector2<double>[] ProcessSegment(Vector2<double> currentPoint)
    {
        return Points.ToArray();
    }
}