using System;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.MathTests;

[TestFixture]
public class WorldPoseTests
{
    private static readonly WorldPosition FarOut = WorldPosition.FromNanometers(
        Int128.Parse("1000000000000000000000000000000"), -7, Int128.Parse("-250000000000000000000000000000"));

    // What a pose places takes its turn and scale after its own and stands where its frame puts the way.
    [Test]
    public void APlacedPose_StandsWhereItsFrameSays()
    {
        var parent = new WorldPose(FarOut, Matrix4x4.CreateScale<double>(2));
        var local = Matrix4x4.CreateRotationY<double>(Math.PI / 2);
        local.TranslationVector = new Vector3<double>(1, 0.25, 0);

        var placed = parent.Place(local);

        Assert.Multiple(() =>
        {
            Assert.That(placed.Position, Is.EqualTo(FarOut + new Vector3<double>(2, 0.5, 0)));
            Assert.That(placed.Linear, Is.EqualTo(
                Matrix4x4.CreateRotationY<double>(Math.PI / 2) * Matrix4x4.CreateScale<double>(2)));
        });
    }

    // The whole as one matrix is only given against a near origin, so its way is as exact far out as near.
    [Test]
    public void AgainstANearOrigin_TheWayIsExact()
    {
        var pose = new WorldPose(FarOut + new Vector3<double>(0.000000001, 0.25, -3), Matrix4x4<double>.Identity);

        var matrix = pose.RelativeTo(FarOut);

        Assert.That(matrix.TranslationVector, Is.EqualTo(new Vector3<double>(0.000000001, 0.25, -3)));
    }

    [Test]
    public void APointTakenIntoTheFrame_ComesBackWhereItWas()
    {
        var turn = Matrix4x4.CreateFromYawPitchRoll<double>(0.7, -0.4, 1.1) * Matrix4x4.CreateScale<double>(3);
        var pose = new WorldPose(FarOut, turn);
        var local = new Vector3<double>(1.5, -2, 0.125);

        var back = pose.ToLocal(pose.Transform(local));

        Assert.That((back - local).Length(), Is.LessThan(1e-9));
    }

    [Test]
    public void IntoAFlatFrame_APointIsNought()
    {
        var pose = new WorldPose(FarOut, Matrix4x4.CreateScale<double>(1, 0, 1));

        Assert.That(pose.ToLocal(FarOut + new Vector3<double>(1, 2, 3)), Is.EqualTo(Vector3<double>.Zero));
    }

    // The way given with its turn is left out: a pose's way is its position alone.
    [Test]
    public void AWayGivenWithTheTurn_IsLeftOut()
    {
        var turn = Matrix4x4.CreateRotationX<double>(0.3);
        turn.TranslationVector = new Vector3<double>(5, 5, 5);

        var pose = new WorldPose(FarOut, turn);

        Assert.Multiple(() =>
        {
            Assert.That(pose.Linear.TranslationVector, Is.EqualTo(Vector3<double>.Zero));
            Assert.That(pose.Transform(Vector3<double>.Zero), Is.EqualTo(FarOut));
        });
    }
}
