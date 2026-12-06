using System.Collections.Specialized;
using Adamantium.Mathematics;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Media;

public class PolyCubicBezierSegment : PathSegment
{
    public PolyCubicBezierSegment()
    {
        
    }

    public PolyCubicBezierSegment(IEnumerable<Vector2<double>> points, bool isStroked)
    {
        Points = new PointsCollection(points);
        IsStroked = isStroked;
    }
    
    // Registered on THIS type. It said PolylineSegment - which this does not derive from - so every write to Points
    // threw "not registered", and PolyCubicBezierTo has therefore never drawn anything at all.
    public static readonly AdamantiumProperty PointsProperty =
        AdamantiumProperty.Register(nameof(Points), typeof(PointsCollection), typeof(PolyCubicBezierSegment),
            new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, PointsChangedCallback));

    private static void PointsChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is PolyCubicBezierSegment segment)
        {
            if (e.OldValue is PointsCollection collection1)
                collection1.CollectionChanged -= segment.PointsOnCollectionChanged;

            if (e.NewValue is PointsCollection collection2)
                collection2.CollectionChanged += segment.PointsOnCollectionChanged;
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

    public override PathSegment Clone() => new PolyCubicBezierSegment { Points = Copied(Points), IsStroked = IsStroked };

    internal override Vector2<double>[] ProcessSegment(Vector2<double> currentPoint)
    {
        var bezierPoints = new List<CubicBezierPoint>();
        for (int i = 0; i < Points.Count; i += 3)
        {
            var c1 = Points[i];
            var c2 = Points[i + 1];
            var p3 = Points[i + 2];
            bezierPoints.Add(new CubicBezierPoint(currentPoint, p3, c1, c2));
            currentPoint = p3;
        }


        var points = new List<Vector2<double>>();
        foreach (var bezierPoint in bezierPoints)
        {
            MathHelper.Curves.AppendCubicBezier(
                bezierPoint.Point1,
                bezierPoint.ControlPoint1,
                bezierPoint.ControlPoint2,
                bezierPoint.Point2,
                20,
                points);
        }

        return points.ToArray();
    }

    internal override void AppendCurves(Curves.PathCurveBuilder builder)
    {
        for (var i = 0; i + 2 < Points.Count; i += 3)
        {
            builder.CubicTo(Points[i], Points[i + 1], Points[i + 2]);
        }
    }
}