using System;
using Adamantium.DarkMatter;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Physics;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

// Bodies near a gravity source: they fall to it, and go and turn with it.
public partial class PhysicsServiceTests
{
    private const double GlobeRadius = 1000;
    private static readonly WorldPosition GlobeCenter = new(4e8, -2e7, 1e8);
    private static readonly Vector3<double> SpinAxis = Vector3<double>.Normalize(new Vector3<double>(1, 5, 2));

    // The ground flies a kilometer a frame and spins: a box over it, no child of it, falls and lies on it.
    [TestCase(1.0)]
    [TestCase(2.0)]
    public void ABoxOverAFlyingSpinningGlobe_FallsToItsGround_AndRidesWithIt(double scale)
    {
        UseSteppedPhysics();
        var globe = AddGlobe(scale);
        var up = Vector3<double>.UnitX;
        AddGlobeGround(globe, up);
        var box = AddBox("Box", new WorldPosition(StandOver(globe, up, GlobeRadius * scale + 4)), 0.5);

        Play();
        Fly(globe, 5);
        var stood = StandFrom(globe, box);
        Fly(globe, 1);
        var stands = StandFrom(globe, box);

        Assert.Multiple(() =>
        {
            Assert.That(stood.Length() - GlobeRadius * scale, Is.EqualTo(0.5).Within(0.03), "it lies on the ground");
            Assert.That((stands - stood).Length(), Is.LessThan(1e-3), "it rides with the ground");
            Assert.That(_physics.GetLinearVelocity(box).Length(), Is.LessThan(0.01f));
        });
    }

    // Whatever looks at the box between the globe's move and the physics' frame finds it on the globe, not a frame's
    // way behind; one set by hand in that frame is where it was set, on the globe too.
    [Test]
    public void ABoxOnAGlobeMovedAheadOfThePhysics_IsFoundOnIt()
    {
        UseSteppedPhysics();
        var globe = AddGlobe(1);
        AddGlobeGround(globe, Vector3<double>.UnitX);
        var box = AddBox("Box", new WorldPosition(StandOver(globe, Vector3<double>.UnitX, GlobeRadius + 0.5)), 0.5);
        Play();
        Fly(globe, 1);
        var stood = StandFrom(globe, box);
        var strayed = 0.0;
        for (var frame = 0; frame < 30; frame++)
        {
            globe.Transform.Position += new Vector3<double>(2.5e6, 300, 0);
            globe.Transform.Rotation = Quaternion.CreateFromAxisAngle(SpinAxis, 0.3) * globe.Transform.Rotation;
            _physics.FollowGravitySources();
            strayed = Math.Max(strayed, (StandFrom(globe, box) - stood).Length());
            Frame(FrameSeconds);
            strayed = Math.Max(strayed, (StandFrom(globe, box) - stood).Length());
        }

        var speed = _physics.GetLinearVelocity(box).Length();
        box.Transform.Position = new WorldPosition(StandOver(globe, Vector3<double>.UnitX, GlobeRadius + 50));
        globe.Transform.Position += new Vector3<double>(2.5e6, 300, 0);
        _physics.FollowGravitySources();
        Frame(FrameSeconds);

        TestContext.Out.WriteLine($"strayed {strayed:E2} m, goes at {speed:E2} m/s");
        Assert.Multiple(() =>
        {
            Assert.That(strayed, Is.LessThan(1e-3));
            Assert.That(speed, Is.LessThan(0.01f), "at rest all along");
            Assert.That(StandFrom(globe, box).Length(), Is.EqualTo(GlobeRadius + 50).Within(0.05),
                "where it was set by hand");
        });
    }

    // A box under the globe in the tree does not have its transform touched while the globe carries it.
    [Test]
    public void AChildRestingOnAFlyingGlobe_KeepsItsPlaceUnderIt()
    {
        UseSteppedPhysics();
        var globe = AddGlobe(1);
        AddGlobeGround(globe, Vector3<double>.UnitX);
        var box = MakeBox("Box", new WorldPosition(GlobeRadius + 2, 0, 0), 0.5, globe);
        Settle();

        Play();
        Fly(globe, 4);
        var stood = box.Transform.Position;
        Fly(globe, 1);

        Assert.Multiple(() =>
        {
            Assert.That(stood.X, Is.EqualTo(GlobeRadius + 0.5).Within(0.02));
            Assert.That((box.Transform.Position - stood).Length(), Is.LessThan(1e-4));
        });
    }

    // Out of the reach it falls as the scene has it; carried in by hand, to the globe.
    [Test]
    public void ABoxBroughtIntoTheReach_IsPulledByTheGlobe()
    {
        UseSteppedPhysics();
        var globe = AddGlobe(1);
        var box = AddBox("Box", new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 5000)), 0.5);

        Play();
        Frames(0.5);
        var there = _physics.GetLinearVelocity(box);
        box.Transform.Position = new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 2000));
        _physics.SetLinearVelocity(box, Vector3F.Zero);
        Frames(1);
        var toCenter = Vector3<double>.Normalize(globe.Transform.Position - box.Transform.Position).As<float>();

        Assert.Multiple(() =>
        {
            Assert.That(there.Y, Is.EqualTo(9.81f * 0.5f).Within(0.3f), "the scene's gravity");
            Assert.That(Vector3F.Dot(_physics.GetLinearVelocity(box), toCenter), Is.EqualTo(9.81f / 4).Within(0.1f),
                "a quarter of the pull at twice the radius");
        });
    }

    [Test]
    public void AGlobeSwitchedOff_LeavesItsBodiesToTheScene()
    {
        UseSteppedPhysics();
        var globe = AddGlobe(1);
        var box = AddBox("Box", new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 1500)), 0.5);
        Play();
        Frames(0.5);

        globe.GetComponent<TestGravitySource>().IsEnabled = false;
        Settle();
        var from = box.Transform.Position;
        _physics.SetLinearVelocity(box, Vector3F.Zero);
        Frames(1);

        var way = box.Transform.Position - from;
        Assert.Multiple(() =>
        {
            Assert.That(way.Y, Is.EqualTo(9.81 / 2).Within(0.3));
            Assert.That(Math.Abs(way.X) + Math.Abs(way.Z), Is.LessThan(0.2));
        });
    }

    [Test]
    public void AStepHook_IsToldOfABodyInItsGlobesFrame()
    {
        UseSteppedPhysics();
        var globe = AddGlobe(1);
        var near = AddBox("Near", new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 1100)), 0.5);
        var far = AddBox("Far", new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 1e7)), 0.5);
        Assert.That(_physics.TryFindFrame(globe, out _), Is.False, "no game plays");
        Play();
        Frames(0.1);

        Assert.That(_physics.TryFindFrame(globe, out var frame), Is.True);
        _physics.TryFindBody(near, out var held);
        _physics.TryFindBody(far, out var loose);
        var (ofHeld, ofLoose) = (new FrameHook(held), new FrameHook(loose));
        _physics.AddStepHook(ofHeld);
        _physics.AddStepHook(ofLoose);
        Frames(0.1);

        Assert.Multiple(() =>
        {
            Assert.That(ofHeld.Frame, Is.EqualTo(frame));
            Assert.That(ofLoose.Frame, Is.EqualTo(ReferenceFrame.World));
            Assert.That(ofLoose.Step, Is.EqualTo(ofHeld.Step).And.GreaterThan(0), "one step for all");
            Assert.That(frame, Is.Not.EqualTo(ReferenceFrame.World));
            Assert.That(_physics.TryFindFrame(near, out _), Is.False, "it pulls nothing");
        });
    }

    // While its ground is still being made nothing falls through where it will be; once made, the game goes on.
    [TestCase(false)]
    [TestCase(true)]
    public void WhileTheGroundIsBeingMade_NothingFalls(bool onOwnThread)
    {
        if (onOwnThread)
        {
            _physics = WithProcessor(new PhysicsService(_world));
            _world.AddService(_physics);
            Settle();
        }
        else
        {
            UseSteppedPhysics();
        }

        var globe = AddGlobe(1);
        var source = globe.GetComponent<TestGravitySource>();
        source.IsGroundReady = false;
        var box = AddBox("Box", new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 1100)), 0.5);

        Play();
        Fly(globe, 0.5);
        var waiting = StandFrom(globe, box).Length();
        source.IsGroundReady = true;
        Fly(globe, 0.5);

        Assert.Multiple(() =>
        {
            Assert.That(waiting, Is.EqualTo(1100).Within(1e-3), "it waits, and rides with the globe");
            Assert.That(StandFrom(globe, box).Length(), Is.LessThan(1099.5));
        });
    }

    // Ground that pulls nothing - a terrain - is waited for alike, but not once it is switched off.
    [Test]
    public void GroundThatPullsNothing_IsWaitedForToo()
    {
        UseSteppedPhysics();
        var ground = new TestMadeGround { IsGroundReady = false };
        var land = new Entity(null, "Land");
        land.AddComponent(ground);
        _world.EntityManager.AddEntity(land);
        var box = AddBox("Box", new WorldPosition(0, 0, 0), 0.5);
        Play();
        Frames(0.5);
        var waiting = box.Transform.Position.Y;
        ground.IsEnabled = false;
        Frames(0.5);

        Assert.Multiple(() =>
        {
            Assert.That(waiting, Is.Zero.Within(1e-6));
            Assert.That(box.Transform.Position.Y, Is.GreaterThan(0.5), "down is plus Y");
        });
    }

    // Two boxes on a rod cross into the reach as one: the rod still holds them once both are in it.
    [Test]
    public void JoinedBoxes_CrossTogether_AndStayJoined()
    {
        UseSteppedPhysics();
        var globe = AddGlobe(1);
        var near = AddBox("Near", new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 3010)), 0.5);
        var far = AddBox("Far", new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 3013)), 0.5);
        near.AddComponent(new FixedJoint { ConnectedBody = far });
        Settle();
        Play();
        Frames(0.1);

        var toCenter = Vector3<double>.Transform(-Vector3<double>.UnitX, globe.Transform.Rotation).As<float>();
        _physics.SetLinearVelocity(near, toCenter * 40);
        _physics.SetLinearVelocity(far, toCenter * 40);
        Fly(globe, 1);

        Assert.Multiple(() =>
        {
            Assert.That(StandFrom(globe, near).Length(), Is.LessThan(2990));
            Assert.That((near.Transform.Position - far.Transform.Position).Length(), Is.EqualTo(3).Within(0.05));
        });
    }

    // Ground set over the globe by hand, no child of it, stays where it is in the world while the globe turns under it.
    [Test]
    public void GroundThatIsNoChild_StaysInTheWorld_WhileTheGlobeTurns()
    {
        UseSteppedPhysics();
        var globe = AddGlobe(1);
        var place = new WorldPosition(StandOver(globe, Vector3<double>.UnitX, 1100));
        var slab = MakeBox("Slab", place, 2);
        slab.GetComponent<RigidBody>().Kind = BodyKind.Static;
        _world.EntityManager.AddEntity(slab, _world.MainScene);
        Settle();

        Play();
        for (var frame = 0; frame < 30; frame++)
        {
            globe.Transform.Rotation = Quaternion.CreateFromAxisAngle(SpinAxis, frame * 0.02);
            Frame(FrameSeconds);
        }

        var met = _physics.RayCast(place - new Vector3<double>(0, 10, 0), Vector3F.UnitY, 20, out var hit);
        Assert.Multiple(() =>
        {
            Assert.That(met && hit.Entity == slab, Is.True);
            Assert.That(hit.Distance, Is.EqualTo(8).Within(0.7f));
            Assert.That((slab.Transform.Position - place).Length(), Is.Zero);
        });
    }

    private Entity AddGlobe(double scale)
    {
        var globe = new Entity(null, "Globe");
        globe.Transform.Position = GlobeCenter;
        globe.Transform.BaseScale = new Vector3F((float)scale);
        globe.Transform.Rotation = Quaternion.CreateFromAxisAngle(SpinAxis, 0.7);
        globe.AddComponent(new TestGravitySource());
        _world.EntityManager.AddEntity(globe, _world.MainScene);
        Settle();
        return globe;
    }

    private void AddGlobeGround(Entity globe, Vector3<double> up)
    {
        var ground = new Entity(globe, "Ground");
        ground.Transform.Position = new WorldPosition(up * (GlobeRadius - 1));
        ground.AddComponent(new BoxCollider { Size = new Vector3F(2, 40, 40) });
        ground.AddComponent(new RigidBody { Kind = BodyKind.Static });
        Settle();
    }

    private void Fly(Entity globe, double seconds)
    {
        var frames = (int)Math.Round(seconds / FrameSeconds);
        for (var frame = 0; frame < frames; frame++)
        {
            globe.Transform.Position += new Vector3<double>(1000, 300, 0);
            globe.Transform.Rotation = Quaternion.CreateFromAxisAngle(SpinAxis, 0.002) * globe.Transform.Rotation;
            Frame(FrameSeconds);
        }
    }

    private static Vector3<double> StandOver(Entity globe, Vector3<double> up, double distance) =>
        globe.Transform.Position.ToVector() + Vector3<double>.Transform(up * distance, globe.Transform.Rotation);

    private static Vector3<double> StandFrom(Entity globe, Entity entity) =>
        Vector3<double>.Transform(entity.Transform.Position - globe.Transform.Position,
            Quaternion<double>.Conjugate(globe.Transform.Rotation));
}
