using Adamantium.Mathematics;
using Adamantium.Mathematics.Triangulation;

namespace Adamantium.UI.Core.Media;

public class StreamGeometryContext : IFigureSegments
{
    private PathFigure figure;
    private List<PathFigure> figures = new List<PathFigure>();
    private List<MeshContour> contours = new List<MeshContour>();
    private bool isProcessed;

    public IFigureSegments BeginFigure(Vector2<double> startPoint, bool isFilled, bool isClosed)
    {
        figure = new PathFigure();
        figure.StartPoint = startPoint;
        figure.IsFilled = isFilled;
        figure.IsClosed = isClosed;
        figure.Segments = new PathSegmentCollection();
        figures.Add(figure);
        return this;
    }

    IFigureSegments IFigureSegments.CloseFigure()
    {
        if (figure != null) figure.IsClosed = true;
        return this;
    }

    IFigureSegments IFigureSegments.LineTo(Vector2<double> point, bool isStroked)
    {
        figure.Segments.Add(new LineSegment(point, isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.LineTo(double x, double y, bool isStroked)
    {
        figure.Segments.Add(new LineSegment(new Vector2<double>(x, y), isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.PolylineLineTo(IEnumerable<Vector2<double>> points, bool isStroked)
    {
        figure.Segments.Add(new PolylineSegment(points, isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.ArcTo(Vector2<double> point, Size<double> size, double rotationAngle, bool isLargeArc, SweepDirection sweepDirection,
        bool isStroked)
    {
        figure.Segments.Add(new ArcSegment(point, size, rotationAngle, isLargeArc, sweepDirection, isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.QuadraticBezierTo(Vector2<double> controlPoint, Vector2<double> point, bool isStroked)
    {
        figure.Segments.Add(new QuadraticBezierSegment(controlPoint, point, isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.CubicBezierTo(Vector2<double> controlPoint1, Vector2<double> controlPoint2, Vector2<double> point, bool isStroked)
    {
        figure.Segments.Add(new CubicBezierSegment(controlPoint1, controlPoint2, point, isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.PolyQuadraticBezierTo(IEnumerable<Vector2<double>> points, bool isStroked)
    {
        figure.Segments.Add(new PolyQuadraticBezierSegment(points, isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.PolyCubicBezierTo(IEnumerable<Vector2<double>> points, bool isStroked)
    {
        figure.Segments.Add(new PolyCubicBezierSegment(points, isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.BSplineTo(IEnumerable<Vector2<double>> points, bool isStroked)
    {
        figure.Segments.Add(new BSplineSegment(points, isStroked));
        return this;
    }

    IFigureSegments IFigureSegments.NurbsTo(IEnumerable<Vector2<double>> points, bool isUniform, bool useCustomDegree, int degree, bool isStroked)
    {
        figure.Segments.Add(new NurbsSegment(points, isUniform, useCustomDegree, degree, isStroked));
        return this;
    }

    /// <summary>The figures this context has been given, in the order they were begun. Read by anything that has to
    /// state the geometry again rather than draw it - writing it back out as SVG path data, for one.</summary>
    public IReadOnlyList<PathFigure> Figures => figures;

    /// <summary>A context of its own holding these figures cloned.</summary>
    internal StreamGeometryContext Clone()
    {
        var clone = new StreamGeometryContext();
        foreach (var each in figures)
        {
            clone.figures.Add(each?.Clone());
        }

        clone.figure = clone.figures.Count > 0 ? clone.figures[^1] : null;
        return clone;
    }

    internal void ProcessFigures()
    {
        if (isProcessed) return;

        foreach (var pathFigure in figures)
        {
            pathFigure?.ProcessSegments();
        }

        isProcessed = true;
    }

    internal int SegmentsCount => figure.Segments.Count;

    internal PathSegment GetLastSegment()
    {
        return figure.Segments[^1];
    }

    /// <summary>Whether each figure, in the order of <see cref="GetContours"/>, is filled.</summary>
    internal bool[] GetFilled()
    {
        var filled = new bool[figures.Count];
        for (var i = 0; i < figures.Count; i++) filled[i] = figures[i]?.IsFilled ?? false;
        return filled;
    }

    internal MeshContour[] GetContours()
    {
        contours.Clear();
        foreach (var pathFigure in figures)
        {
            // Propagate the figure's open/closed state. MeshContour defaults isGeometryClosed=true, so omitting it
            // forced EVERY figure closed - which is why an open glyph (a check mark / arc, figure.IsClosed=false from
            // the missing 'Z') still got the phantom closing edge in its stroke and looked like a triangle.
            var contour = new MeshContour(pathFigure.Points, pathFigure.IsClosed);
            contours.Add(contour);
        }

        return contours.ToArray();
    }
}