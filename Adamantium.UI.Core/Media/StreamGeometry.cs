using Adamantium.Mathematics;
using Adamantium.Mathematics.Triangulation;
using Adamantium.ProceduralGeometry;

namespace Adamantium.UI.Core.Media;

public sealed class StreamGeometry : Geometry
{
    private Rect bounds;
    private StreamGeometryContext context;

    public StreamGeometry()
    {
        context = new StreamGeometryContext();
    }

    public override Rect Bounds => bounds;

    /// <summary>The figures it holds. What a reader needs to state the geometry again instead of drawing it.</summary>
    public IReadOnlyList<PathFigure> Figures => context.Figures;

    protected internal override List<(Vector2<double>[] Points, bool IsClosed)> FiguresCore()
    {
        context.ProcessFigures();
        var figures = new List<(Vector2<double>[] Points, bool IsClosed)>();
        foreach (var figure in context.Figures)
        {
            if (figure is { Points.Count: > 0 })
            {
                figures.Add((figure.Points.ToArray(), figure.IsClosed));
            }
        }

        return figures;
    }

    /// <summary>Its filled figures under its own <see cref="FillRule"/>.</summary>
    internal override (List<Vector2<double>[]> Rings, FillRule Rule) Area()
    {
        context.ProcessFigures();
        var rings = new List<Vector2<double>[]>();
        foreach (var figure in context.Figures)
        {
            if (figure is { IsFilled: true, Points.Count: >= 3 })
            {
                var points = figure.Points.ToArray();
                if (Transform is { } transform)
                {
                    Vector2<double>.TransformCoordinate(points, transform.Matrix, points);
                }

                rings.Add(points);
            }
        }

        return (rings, FillRule);
    }

    public StreamGeometryContext Open()
    {
        context = new StreamGeometryContext();
        // Reopening REPLACES the figures, so the tessellated mesh no longer describes this geometry. Without saying so,
        // ProcessGeometry sees IsProcessed and keeps the mesh built from the FIRST content for good - and a Polygon
        // (which reopens its one StreamGeometry on every render) would draw its original outline forever while layout
        // moved and resized the slot under it.
        InvalidateGeometry();
        return context;
    }

    public static readonly AdamantiumProperty FillRuleProperty = AdamantiumProperty.Register(nameof(FillRule),
       typeof(FillRule), typeof(StreamGeometry),
       new PropertyMetadata(FillRule.EvenOdd, PropertyMetadataOptions.AffectsRender));

    protected internal override FillRule CurveFillRule => FillRule;

    public FillRule FillRule
    {
        get => GetValue<FillRule>(FillRuleProperty);
        set => SetValue(FillRuleProperty, value);
    }

    protected override Geometry CloneCore() => new StreamGeometry { context = context.Clone(), FillRule = FillRule };

    public override void RecalculateBounds()
    {
        context.ProcessFigures();
        var contours = context.GetContours();
        var points = new List<Vector2<double>>();
        foreach (var contour in contours)
        {
            points.AddRange(contour.Points);
        }

        // Where it is drawn: under its own transform, as its mesh and curves are.
        var placed = points.ToArray();
        if (Transform is { } transform)
        {
            Vector2<double>.TransformCoordinate(placed, transform.Matrix, placed);
        }

        bounds = Rect.FromPoints(placed);
    }

    private protected override bool AppendCurves(Curves.PathCurveBuilder builder)
    {
        foreach (var figure in context.Figures)
        {
            figure.AppendCurves(builder);
        }

        return true;
    }

    protected internal override void ProcessGeometryCore(GeometryType geometryType)
    {
        context.ProcessFigures();
        var contours = context.GetContours();
        Mesh.Clear();

        if (geometryType == GeometryType.Outlined)
        {
            Mesh.AddContours(contours);
            return;
        }

        // Only the filled figures are cut into triangles, as PathGeometry does; the others are outlines and are stroked
        // as they were given. Cutting a page of open lines as one area took seconds and drew nothing.
        var filled = context.GetFilled();
        var toFill = new List<MeshContour>();
        for (var i = 0; i < contours.Length; i++)
        {
            if (filled[i]) toFill.Add(contours[i]);
        }

        if (toFill.Count > 0)
        {
            var polygon = new Polygon();
            polygon.FillRule = FillRule;
            polygon.AddContours(toFill.ToArray());

            var points = polygon.FillIndirect();
            Mesh.AddContours(toFill);
            Mesh.SetPoints(points);
        }

        for (var i = 0; i < contours.Length; i++)
        {
            if (!filled[i]) Mesh.AddContour(contours[i]);
        }
    }
}