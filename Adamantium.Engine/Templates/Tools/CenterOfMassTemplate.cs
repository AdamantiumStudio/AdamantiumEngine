using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;

namespace Adamantium.Engine.Templates.Tools;

/// <summary>A center of mass as drawings mark it - a disc of two dark quarters and two light ones, in the XY plane - and an
/// arrow along each axis, a unit long.</summary>
public class CenterOfMassTemplate : BaseToolTemplate
{
    private const double DiscSize = 0.32;
    private const double QuarterSize = 0.27;
    private const double ArmStart = 0.22;
    private const double TipLength = 0.22;
    private const double TipSize = 0.1;
    private const int Tesselation = 32;

    public CenterOfMassTemplate()
    {
        baseScale = Vector3F.One;
    }

    public override Entity BuildEntity(Entity owner, string name)
    {
        var root = new Entity(owner, name);
        var tip = Shapes.Cone.GenerateGeometry(GeometryType.Solid, TipLength, TipSize, 0, Tesselation,
            Matrix4x4.CreateRotationZ<double>(float.DegreesToRadians(-90)) * Matrix4x4.CreateTranslation<double>(1, 0, 0));
        Arm(root, "RightAxis", Vector3<double>.UnitX, tip, Colors.Red);
        Arm(root, "UpAxis", Vector3<double>.UnitY, tip.Clone(Matrix4x4.CreateRotationZ<double>(float.DegreesToRadians(90))),
            Colors.Green);
        Arm(root, "ForwardAxis", Vector3<double>.UnitZ, tip.Clone(Matrix4x4.CreateRotationY<double>(float.DegreesToRadians(-90))),
            Colors.Blue);

        var disc = BuildSubEntity(root, "Center", Sector(DiscSize, 0, 360), Colors.Black, BoundingVolume.OrientedBox);
        // Lit up, only its light quarters change, so it still reads as the mark it is.
        disc.GetComponent<Material>().HighlightColor = Colors.Black.ToVector4();
        BuildSubEntity(disc, "FirstQuarter", Sector(QuarterSize, 0, 90), Colors.White);
        BuildSubEntity(disc, "SecondQuarter", Sector(QuarterSize, 180, 90), Colors.White);
        return root;
    }

    private void Arm(Entity root, string name, Vector3<double> along, Mesh tip, Color color)
    {
        var line = Shapes.Line.GenerateGeometry(GeometryType.Outlined, along * ArmStart, along, 0);
        var arm = BuildSubEntity(root, name, line, color);
        BuildSubEntity(arm, name + "Manipulator", tip, color, BoundingVolume.OrientedBox);
    }

    private static Mesh Sector(double size, double start, double sweep) =>
        Shapes.Ellipse.GenerateGeometry(GeometryType.Solid, sweep < 360 ? EllipseType.Sector : EllipseType.EdgeToEdge,
            new Vector2<double>(size), start, sweep, true, Tesselation).ClearNormals();
}
