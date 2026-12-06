using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;

namespace Adamantium.UI.Core.Media;

public class LineGeometry : Geometry
{
   private Rect bounds;

   public static readonly AdamantiumProperty StartPointProperty =
      AdamantiumProperty.Register(nameof(StartPoint), typeof(Vector2<double>), typeof(LineGeometry),
         new PropertyMetadata(new Vector2<double>(0), PropertyMetadataOptions.AffectsMeasure));
      
   public static readonly AdamantiumProperty EndPointProperty =
      AdamantiumProperty.Register(nameof(EndPoint), typeof(Vector2<double>), typeof(LineGeometry),
         new PropertyMetadata(new Vector2<double>(0), PropertyMetadataOptions.AffectsMeasure));

   public override Rect Bounds => bounds;

   public Vector2<double> StartPoint
   {
      get => GetValue<Vector2<double>>(StartPointProperty);
      set => SetValue(StartPointProperty, value);
   }

   public Vector2<double> EndPoint
   {
      get => GetValue<Vector2<double>>(EndPointProperty);
      set => SetValue(EndPointProperty, value);
   }

   public LineGeometry()
   {
   }

   static LineGeometry()
   {
      IsClosedProperty.OverrideMetadata(typeof(LineGeometry), new PropertyMetadata(false));
   }

   public LineGeometry(Vector2<double> startPoint, Vector2<double> endPoint) : this()
   {
      StartPoint = startPoint;
      EndPoint = endPoint;
      bounds = new Rect(startPoint, endPoint);
   }

   public override void RecalculateBounds()
   {
      // Derive bounds from the actual end points, not the mesh: the mesh is empty until ProcessGeometry runs,
      // and bounds are queried earlier (e.g. Shape.MeasureOverride calls Data.RecalculateBounds()).
      // Where it is drawn: under its own transform, as its mesh is.
      Vector2<double>[] ends = [StartPoint, EndPoint];
      if (Transform is { } transform)
      {
         Vector2<double>.TransformCoordinate(ends, transform.Matrix, ends);
      }

      bounds = Rect.FromPoints(ends);
   }
      
   protected override Geometry CloneCore() => new LineGeometry { StartPoint = StartPoint, EndPoint = EndPoint };

   protected internal override void ProcessGeometryCore(GeometryType geometryType)
   {
      CreateLine();
   }

   // The line alone: made again - its transform changed - it is not added to the one made before.
   private void CreateLine()
   {
      Mesh.Clear();
      Mesh.AddContour(new [] { (Vector3<double>)StartPoint, (Vector3<double>)EndPoint }, false);
   }
}