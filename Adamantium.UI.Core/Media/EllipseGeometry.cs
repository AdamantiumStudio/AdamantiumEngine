using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;

namespace Adamantium.UI.Core.Media;

public sealed class EllipseGeometry : Geometry
{
   private Rect bounds;
      
   public static readonly AdamantiumProperty RadiusXProperty = AdamantiumProperty.Register(nameof(RadiusX),
      typeof(Double), typeof(EllipseGeometry), new PropertyMetadata((Double)0, PropertyMetadataOptions.AffectsMeasure));

   public static readonly AdamantiumProperty RadiusYProperty = AdamantiumProperty.Register(nameof(RadiusY),
      typeof(Double), typeof(EllipseGeometry), new PropertyMetadata((Double)0, PropertyMetadataOptions.AffectsMeasure));

   public static readonly AdamantiumProperty CenterProperty = AdamantiumProperty.Register(nameof(Center),
      typeof(Vector2<double>), typeof(EllipseGeometry), new PropertyMetadata(Vector2<double>.Zero, PropertyMetadataOptions.AffectsArrange));

   public static readonly AdamantiumProperty StartAngleProperty = AdamantiumProperty.Register(nameof(StartAngle),
      typeof(Double), typeof(EllipseGeometry), new PropertyMetadata((Double)0, PropertyMetadataOptions.AffectsRender));

   public static readonly AdamantiumProperty SweepAngleProperty = AdamantiumProperty.Register(nameof(SweepAngle),
      typeof(Double), typeof(EllipseGeometry), new PropertyMetadata((Double)360, PropertyMetadataOptions.AffectsRender));
   
   public static readonly AdamantiumProperty EllipseTypeProperty = AdamantiumProperty.Register(nameof(EllipseType),
      typeof(EllipseType), typeof(EllipseGeometry), new PropertyMetadata(EllipseType.Sector, PropertyMetadataOptions.AffectsRender));


   public Double RadiusX
   {
      get => GetValue<Double>(RadiusXProperty);
      set => SetValue(RadiusXProperty, value);
   }

   public Double RadiusY
   {
      get => GetValue<Double>(RadiusYProperty);
      set => SetValue(RadiusYProperty, value);
   }

   public Double StartAngle
   {
      get => GetValue<Double>(StartAngleProperty);
      set => SetValue(StartAngleProperty, value);
   }

   public Double SweepAngle
   {
      get => GetValue<Double>(SweepAngleProperty);
      set => SetValue(SweepAngleProperty, value);
   }

   public EllipseType EllipseType
   {
      get => GetValue<EllipseType>(EllipseTypeProperty);
      set => SetValue(EllipseTypeProperty, value);
   }

   public Vector2<double> Center
   {
      get => GetValue<Vector2<double>>(CenterProperty);
      set => SetValue(CenterProperty, value);
   }

   public EllipseGeometry()
   {
      IsClosed = true;
      TesselationFactor = 80;
   }

   public EllipseGeometry(Rect rect, Double startAngle = 0, Double sweepAngle = 360, EllipseType ellipseType = EllipseType.Sector) : this()
   {
      bounds = rect;
      RadiusX = rect.Width/2;
      RadiusY = rect.Height/2;
      Center = rect.Center;
      StartAngle = startAngle;
      SweepAngle = sweepAngle;
      EllipseType = ellipseType;
      IsClosed = true;
   }

   public EllipseGeometry(Vector2<double> center, Double radiusX, Double radiusY, Double startAngle = 0, Double sweepAngle = 360, EllipseType ellipseType = EllipseType.Sector) : this()
   {
      bounds = new Rect(center - new Vector2<double>(radiusX, radiusY), new Size<double>(radiusX * 2, radiusY * 2));
      Center = center;
      RadiusX = radiusX;
      RadiusY = radiusY;
      StartAngle = startAngle;
      SweepAngle = sweepAngle;
      EllipseType = ellipseType;
   }

   /// <summary>The part of the ellipse it is (<see cref="ArcSpan"/>): <see cref="StartAngle"/> taken round the turn,
   /// <see cref="SweepAngle"/> past a turn what is left over whole turns, whole turns a turn.</summary>
   public ArcSpan Span => new(StartAngle, SweepAngle);

   public override Rect Bounds => bounds;

   protected override Geometry CloneCore() =>
      new EllipseGeometry(Center, RadiusX, RadiusY, StartAngle, SweepAngle, EllipseType);

   public override void RecalculateBounds()
   {
      bounds = new Rect(Center - new Vector2<double>(RadiusX, RadiusY), new Size<double>(RadiusX * 2, RadiusY * 2));
      if (Transform != null)
      {
         bounds = bounds.TransformToAABB(Transform.Matrix);
      }
   }

   // From its center and radii - not its bounds, which are under its transform once worked out: made again under a
   // changed transform, the ellipse was built from where the old one put it, and the new one put on top.
   protected internal override void ProcessGeometryCore(GeometryType geometryType)
   {
      // Its angles taken round the turn, as every other way of drawing an ellipse takes them.
      var span = Span;
      Mesh = Shapes.Ellipse.GenerateGeometry(
         geometryType,
         EllipseType,
         new Vector2<double>(RadiusX * 2, RadiusY * 2),
         span.Start,
         span.Sweep,
         tessellation: TesselationFactor,
         transform: Matrix4x4.CreateTranslation<double>(Center.X, Center.Y, 0));
   }

   // A whole ellipse as eight cubics, from its start and its way round - where a dash or a trim begins and goes; a part
   // of one is given as its points.
   private protected override bool AppendCurves(Curves.PathCurveBuilder builder)
   {
      var span = Span;
      if (!span.IsWhole || RadiusX <= 0 || RadiusY <= 0)
      {
         return false;
      }

      const int pieces = 8;
      var step = Math.Sign(span.Sweep) * 2 * Math.PI / pieces;
      var reach = 4.0 / 3.0 * Math.Tan(step / 4);
      var center = Center;
      var start = double.DegreesToRadians(span.Start);
      Vector2<double> At(double angle) => center + new Vector2<double>(Math.Cos(angle) * RadiusX, Math.Sin(angle) * RadiusY);
      Vector2<double> Tangent(double angle) => new(-Math.Sin(angle) * RadiusX, Math.Cos(angle) * RadiusY);

      builder.BeginFigure(At(start), true);
      for (var i = 0; i < pieces; i++)
      {
         var from = start + i * step;
         var to = from + step;
         builder.CubicTo(At(from) + Tangent(from) * reach, At(to) - Tangent(to) * reach, At(to));
      }

      builder.EndFigure(true);
      return true;
   }
}