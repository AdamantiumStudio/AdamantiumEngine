using System.Collections.Specialized;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Media;

public class PolyQuadraticBezierSegment : PathSegment
{
    public PolyQuadraticBezierSegment()
    {
        
    }

    public PolyQuadraticBezierSegment(IEnumerable<Vector2<double>> points, bool isStroked)
    {
        Points = new PointsCollection(points);
        IsStroked = isStroked;
    }
    
    // Registered on THIS type, for the same reason the cubic one is: it does not derive from PolylineSegment either, so
    // naming that as the owner made every write to Points throw.
    public static readonly AdamantiumProperty PointsProperty =
        AdamantiumProperty.Register(nameof(Points), typeof(PointsCollection), typeof(PolyQuadraticBezierSegment),
            new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, PointsChangedCallback));

    private static void PointsChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is PolyQuadraticBezierSegment segment)
        {
            if (e.OldValue is PointsCollection collection1) collection1.CollectionChanged -= segment.PointsOnCollectionChanged;
            
            if (e.NewValue is PointsCollection collection2) collection2.CollectionChanged += segment.PointsOnCollectionChanged;
        }
    }
    
    public PointsCollection Points
    {
        get => GetValue<PointsCollection>(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    private void PointsOnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        RaiseComponentUpdated();
    }

    public override PathSegment Clone() =>
        new PolyQuadraticBezierSegment { Points = Copied(Points), IsStroked = IsStroked };

    internal override Vector2<double>[] ProcessSegment(Vector2<double> currentPoint)
    {
        var bezierPoints = new List<QuadraticBezierPoint>();
        for (int i = 0; i < Points.Count; i+=2)
        {
            var p1 = Points[i];
            var p2 = Points[i + 1];
            bezierPoints.Add(new QuadraticBezierPoint(currentPoint, p2, p1));
            currentPoint = p2;
        }

        var points = new List<Vector2<double>>();
        foreach (var bezierPoint in bezierPoints)
        {
            MathHelper.Curves.AppendQuadraticBezier(bezierPoint.Point1, bezierPoint.ControlPoint, bezierPoint.Point2, 20, points);
        }

        return points.ToArray();
    }

    internal override void AppendCurves(Curves.PathCurveBuilder builder)
    {
        for (var i = 0; i + 1 < Points.Count; i += 2)
        {
            builder.QuadraticTo(Points[i], Points[i + 1]);
        }
    }
}