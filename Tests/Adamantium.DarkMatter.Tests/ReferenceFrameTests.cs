using System;
using System.Diagnostics;
using System.Threading;
using Adamantium.DarkMatter.Shapes;
using NUnit.Framework;

namespace Adamantium.DarkMatter.Tests;

/// <summary>Bodies of a frame of reference: pulled toward its center, resting on ground that flies and spins with it,
/// and met by what is asked in the world.</summary>
[TestFixture]
public class ReferenceFrameTests
{
    private const double Radius = 6_371_000;
    private const float Pull = 9.81f;

    private static readonly BoxCollisionShape Crate = new(0.5f, 0.5f, 0.5f);
    private static readonly BoxCollisionShape Slab = new(20, 1, 20);
    private static readonly WorldPosition FarOut = new(1.5e11, -2e9, 3e10);
    private static readonly Quaternion<double> Tilt =
        Quaternion.CreateFromAxisAngle(Vector3<double>.Normalize(new Vector3<double>(1, 2, 3)), 1.1);

    [Test]
    public void ABallsPull_WeakensAboveItsSurface_AndTowardItsCenter()
    {
        var field = GravityField.TowardOrigin(Pull, Radius);

        Assert.Multiple(() =>
        {
            Assert.That(field.PullAt(new WorldPosition(0, -Radius, 0)).Y, Is.EqualTo(Pull).Within(1e-4f));
            Assert.That(field.PullAt(new WorldPosition(2 * Radius, 0, 0)).X, Is.EqualTo(-Pull / 4).Within(1e-4f));
            Assert.That(field.PullAt(new WorldPosition(0, 0, Radius / 2)).Z, Is.EqualTo(-Pull / 2).Within(1e-4f));
            Assert.That(field.PullAt(WorldPosition.Zero), Is.EqualTo(Vector3F.Zero));
        });
    }

    // The ground goes a thousand kilometers a frame and turns under it: the crate falls onto it and lies still there.
    [Test]
    public void ACrateOnAFlyingSpinningBall_FallsToItsGround_AndRestsOnIt()
    {
        using var simulation = new PhysicsSimulation();
        var frame = simulation.AddFrame(GravityField.TowardOrigin(Pull, Radius), FarOut, Tilt);
        var crate = AddOverGround(simulation, frame, 3);

        Fly(simulation, frame, 4);
        var rest = simulation.InterpolatedPoseInFrameOf(crate);
        Fly(simulation, frame, 1);
        var later = simulation.InterpolatedPoseInFrameOf(crate);

        Assert.Multiple(() =>
        {
            Assert.That(rest.Position.X - Radius, Is.EqualTo(0.5).Within(0.01), "it lies on the ground");
            Assert.That((later.Position - rest.Position).Length(), Is.LessThan(1e-4), "it does not creep");
            Assert.That(simulation.LinearVelocityOf(crate).Length(), Is.LessThan(1e-3f));
            Assert.That(simulation.IsSleeping(crate), Is.True, "the frame's motion does not keep it awake");
        });
    }

    [Test]
    public void ABodyOfAFrame_IsReadAndPushedInTheWorld()
    {
        using var simulation = new PhysicsSimulation();
        var frame = simulation.AddFrame(default, FarOut, Tilt);
        var crate = simulation.AddBody(new BodySettings
        {
            Frame = frame, Shape = Crate, Mass = 1, Position = new WorldPosition(100, 0, 0)
        });

        simulation.SetLinearVelocity(crate, new Vector3F(0, 3, 0));
        simulation.Step();

        var stands = FarOut.ToVector() + Vector3<double>.Transform(new Vector3<double>(100, 0, 0), Tilt);
        var away = simulation.PoseOf(crate).Position.ToVector() - stands;
        Assert.Multiple(() =>
        {
            Assert.That(simulation.LinearVelocityOf(crate).Y, Is.EqualTo(3).Within(1e-4f));
            Assert.That(away.Length(), Is.EqualTo(3 * simulation.StepSeconds).Within(1e-3));
            Assert.That(away.Y, Is.EqualTo(3 * simulation.StepSeconds).Within(1e-3), "it went up the world's axis");
        });
    }

    // Standing by the same numbers of their own frames, two bodies are nowhere near each other.
    [Test]
    public void BodiesOfTwoFrames_NeverMeet()
    {
        using var simulation = new PhysicsSimulation(new PhysicsSettings { Gravity = Vector3F.Zero });
        var frame = simulation.AddFrame(default, FarOut, Quaternion<double>.Identity);
        var free = simulation.AddBody(new BodySettings { Shape = Crate, CanSleep = false });
        simulation.AddBody(new BodySettings { Frame = frame, Shape = Crate, Kind = BodyKind.Static });

        for (var step = 0; step < 30; step++)
            simulation.Step();

        Assert.Multiple(() =>
        {
            Assert.That(simulation.PoseOf(free).Position.ToVector().Length(), Is.Zero, "nothing pushed it out");
            Assert.That(simulation.LastStep.TouchingPairs, Is.Zero);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ARayInTheWorld_MeetsTheNearest_WhicheverFrameItIsIn(bool onOwnThread)
    {
        using var simulation = new PhysicsSimulation(new PhysicsSettings { Gravity = Vector3F.Zero });
        var frame = simulation.AddFrame(default, new WorldPosition(10, 0, 0), Quaternion<double>.Identity);
        var inFrame = simulation.AddBody(new BodySettings { Frame = frame, Shape = Crate, Kind = BodyKind.Static });
        var inWorld = simulation.AddBody(new BodySettings
        {
            Shape = Crate, Kind = BodyKind.Static, Position = new WorldPosition(20, 0, 0)
        });
        simulation.Step();
        if (onOwnThread)
            simulation.Start();

        Span<RayHit> hits = stackalloc RayHit[4];
        var before = simulation.RayCast(WorldPosition.Zero, Vector3F.UnitX, 100, hits);
        var first = hits[0].Body;
        var second = hits[1].Body;
        simulation.MoveFrame(frame, new WorldPosition(30, 0, 0), Tilt);
        simulation.RayCast(WorldPosition.Zero, Vector3F.UnitX, 100, out var nearest);
        var met = simulation.CastShape(new SphereCollisionShape(0.1f), new Pose(new WorldPosition(25, 0, 0)),
            new Vector3F(10, 0, 0), out var swept);
        Span<BodyId> overlapped = stackalloc BodyId[4];
        var overlaps = simulation.Overlap(Crate, new Pose(new WorldPosition(30, 0, 0)), overlapped);
        var found = simulation.Find().Within(new BoundingSphere<double>(new Vector3<double>(30, 0, 0), 1)).First();
        simulation.Stop();

        Assert.That(before, Is.EqualTo(2));
        Assert.That(first, Is.EqualTo(inFrame));
        Assert.That(second, Is.EqualTo(inWorld));
        Assert.That(nearest.Body, Is.EqualTo(inWorld), "the frame went behind it");
        Assert.That(met && swept.Body == inFrame, Is.True);
        Assert.That(overlaps, Is.EqualTo(1));
        Assert.That(overlapped[0], Is.EqualTo(inFrame));
        Assert.That(found, Is.EqualTo(inFrame));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PutInAFrame_ABodyStaysWhereItIs_AndGoesOnTheSameWay(bool onOwnThread)
    {
        using var simulation = new PhysicsSimulation(new PhysicsSettings { Gravity = Vector3F.Zero });
        var origin = new WorldPosition(5, 6, 7);
        var frame = simulation.AddFrame(default, origin, Tilt);
        var crate = simulation.AddBody(new BodySettings { Shape = Crate, LinearVelocity = new Vector3F(2, 0, 0) });
        simulation.Step();
        var from = simulation.PoseOf(crate).Position;
        if (onOwnThread)
            simulation.Start();

        var inFrame = Vector3<double>.Transform(from - origin, Quaternion<double>.Conjugate(Tilt));
        simulation.SetPose(crate, frame,
            new Pose(new WorldPosition(inFrame), Quaternion<double>.Conjugate(Tilt).As<float>()));
        var drawn = simulation.InterpolatedPoseOf(crate).Position;
        if (onOwnThread)
        {
            Wait(simulation, 0.3);
            simulation.Stop();
        }
        else
        {
            simulation.Step();
        }

        var way = simulation.PoseOf(crate).Position - from;
        Assert.Multiple(() =>
        {
            Assert.That((drawn - from).Length(), Is.LessThan(1e-5));
            Assert.That(simulation.FrameOf(crate), Is.EqualTo(frame));
            Assert.That((simulation.LinearVelocityOf(crate) - new Vector3F(2, 0, 0)).Length(), Is.LessThan(1e-4f));
            Assert.That(way.X, Is.Positive);
            Assert.That(Math.Abs(way.Y) + Math.Abs(way.Z), Is.LessThan(1e-4));
        });
    }

    [Test]
    public void AFrameTakenOut_LeavesItsBodiesInTheWorldWhereTheyStand()
    {
        using var simulation = new PhysicsSimulation(new PhysicsSettings { Gravity = Vector3F.Zero });
        var frame = simulation.AddFrame(GravityField.TowardOrigin(Pull, Radius), FarOut, Tilt);
        var crate = AddOverGround(simulation, frame, 3);
        simulation.Step();
        var stood = simulation.PoseOf(crate).Position;

        simulation.RemoveFrame(frame);
        simulation.Step();

        Assert.Multiple(() =>
        {
            Assert.That(simulation.FrameOf(crate), Is.EqualTo(ReferenceFrame.World));
            Assert.That((simulation.PoseOf(crate).Position - stood).Length(), Is.LessThan(0.01));
            Assert.That(() => simulation.MoveFrame(frame, FarOut, Tilt), Throws.ArgumentException);
        });
    }

    [Test]
    public void ATouchInAFrame_IsToldInTheWorld()
    {
        using var simulation = new PhysicsSimulation();
        var frame = simulation.AddFrame(GravityField.TowardOrigin(Pull, 1000), new WorldPosition(50, 60, 70), Tilt);
        simulation.AddBody(new BodySettings
        {
            Frame = frame, Shape = Slab, Kind = BodyKind.Static, Position = new WorldPosition(0, 999, 0)
        });
        var crate = simulation.AddBody(new BodySettings
        {
            Frame = frame, Shape = Crate, Position = new WorldPosition(0, 1000.6, 0)
        });

        ContactEventArgs? touch = null;
        for (var step = 0; step < 60 && touch == null; step++)
        {
            simulation.Step();
            foreach (var told in simulation.Contacts)
            {
                touch = told;
            }
        }

        Assert.That(touch, Is.Not.Null);
        Assert.That((touch.Value.Point - simulation.PoseOf(crate).Position).Length(), Is.LessThan(1));
    }

    [Test]
    public void AStepHook_IsToldThePullWhereItsBodyIs()
    {
        using var simulation = new PhysicsSimulation();
        var frame = simulation.AddFrame(GravityField.TowardOrigin(Pull, Radius), FarOut, Tilt);
        var crate = simulation.AddBody(new BodySettings
        {
            Frame = frame, Shape = Crate, Mass = 10, CanSleep = false, Position = new WorldPosition(0, 0, 2 * Radius)
        });
        var hover = new HoverHook(crate);
        simulation.AddStepHook(hover);

        for (var step = 0; step < 60; step++)
            simulation.Step();

        Assert.That(simulation.LinearVelocityOf(crate).Length(), Is.LessThan(1e-3f), "held up against the pull there");
    }

    private static BodyId AddOverGround(PhysicsSimulation simulation, ReferenceFrame frame, double height)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3F.UnitZ, -MathF.PI / 2);
        simulation.AddBody(new BodySettings
        {
            Frame = frame, Shape = Slab, Kind = BodyKind.Static, Position = new WorldPosition(Radius - 1, 0, 0),
            Rotation = turn
        });
        return simulation.AddBody(new BodySettings
        {
            Frame = frame, Shape = Crate, Position = new WorldPosition(Radius + height, 0, 0), Rotation = turn
        });
    }

    private static void Fly(PhysicsSimulation simulation, ReferenceFrame frame, double seconds)
    {
        for (var step = 0; step < seconds * simulation.Settings.StepRate; step++)
        {
            var turned = Quaternion.CreateFromAxisAngle(Vector3<double>.UnitY, step * 0.01) * Tilt;
            simulation.MoveFrame(frame, FarOut + new Vector3<double>(1e6 * step, 0, 0), turned);
            simulation.Step();
        }
    }

    private static void Wait(PhysicsSimulation simulation, double seconds)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            simulation.Update();
            Thread.Sleep(5);
        }
    }
}
