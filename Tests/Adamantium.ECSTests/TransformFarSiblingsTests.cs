using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>Two entities under one owner far from the world's origin - pieces of a planet on its orbit - are drawn as
/// exactly apart as near the origin: a point both hold stays one point.</summary>
[TestFixture]
public class TransformFarSiblingsTests
{
    [TestCase(0, 0, 0)]
    [TestCase(149_597_870_713.7, 31_415_926_535.9, -73_205_080_756.9)]
    public void PointSharedByTwoSiblingsIsDrawnAsOne(double x, double y, double z)
    {
        var worst = 0.0;
        for (var step = 0; step < 200; step++)
        {
            var scene = new PickScene();
            var planet = new Entity(null, "Planet");
            // Moved a little every step, as a planet on its orbit is.
            planet.Transform.Position = new WorldPosition(x + step * 29_780.0 / 60, y + step * 113.7, z - step * 57.3);
            planet.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(
                Vector3<double>.Normalize(new Vector3<double>(0.2, 1, 0.1)), 0.7 + step * 1e-5);
            var first = new Entity(planet, "First");
            first.Transform.Position = new WorldPosition(1_203_417.31, 2_981_774.52, 1_077_340.83);
            var second = new Entity(planet, "Second");
            second.Transform.Position = new WorldPosition(1_203_449.07, 2_981_760.11, 1_077_371.46);
            var shared = new Vector3<double>(1_203_433.5, 2_981_767.25, 1_077_356.125);
            var inFirst = (shared - first.Transform.Position.ToVector()).As<float>();
            var inSecond = (shared - second.Transform.Position.ToVector()).As<float>();
            var eye = planet.Transform.GetWorldMatrix();
            scene.Camera.Owner.Transform.Position = new WorldPosition(
                Vector3<double>.TransformCoordinate(shared + new Vector3<double>(1.5, 2.5, 0.5), eye));

            scene.Place(planet);
            var firstWorld = first.Transform.GetMetadata(scene.Camera).WorldMatrixF;
            var secondWorld = second.Transform.GetMetadata(scene.Camera).WorldMatrixF;
            var byFirst = Vector3F.TransformCoordinate(inFirst, firstWorld);
            var bySecond = Vector3F.TransformCoordinate(inSecond, secondWorld);
            worst = Math.Max(worst, (byFirst - bySecond).Length());
        }

        TestContext.Out.WriteLine($"worst gap {worst:E3} m");
        Assert.That(worst, Is.LessThan(5e-6));
    }
}
