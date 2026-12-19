using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.DarkMatter;
using Adamantium.DarkMatter.Shapes;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Physics;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The game's own work with the physics through the service: queries and contacts told by entities and
/// colliders, and the chains of a body and of the world.</summary>
public partial class PhysicsServiceTests
{
    // A box held up by a hook of the game's own, pushing it against its weight each step: it hangs where it was put, and
    // falls once the hook is taken away.
    [Test]
    public void AStepHookOfTheGames_IsToldOfEachStep_UntilTakenAway()
    {
        UseSteppedPhysics();
        AddGround();
        var box = AddBox("Box", new WorldPosition(0, -3, 0), 0.5);
        var foundBefore = _physics.TryFindBody(box, out _);
        Assert.Throws<InvalidOperationException>(() => _physics.AddStepHook(new HoldingUp(BodyId.None)));
        Play();
        Frame(FrameSeconds);

        var found = _physics.TryFindBody(box, out var body);
        var hook = new HoldingUp(body);
        _physics.AddStepHook(hook);
        _physics.SetLinearVelocity(box, Vector3F.Zero);
        Frame(FrameSeconds);
        var put = box.Transform.Position.Y;
        Frames(0.5);
        var held = box.Transform.Position.Y;
        var steps = hook.Steps;
        _physics.RemoveStepHook(hook);
        Frames(0.3);

        Assert.Multiple(() =>
        {
            Assert.That(foundBefore, Is.False, "no game plays");
            Assert.That(found, Is.True);
            Assert.That(steps, Is.GreaterThan(30));
            Assert.That(held, Is.EqualTo(put).Within(0.01));
            Assert.That(hook.Steps, Is.EqualTo(steps), "told of no step more");
            Assert.That(box.Transform.Position.Y, Is.GreaterThan(put + 0.2), "it falls");
        });
    }

    private sealed class HoldingUp(BodyId body) : IStepHook
    {
        public int Steps;

        public void OnStep(StepActions step)
        {
            Steps++;
            step.ApplyForce(body, -step.Gravity * step.MassOf(body));
        }
    }

    // A box on the ground, a ray from above: the box first, then the ground past it.
    [Test]
    public void ARay_MeetsTheEntityAndItsCollider_AndPassesTheOneExcepted()
    {
        UseSteppedPhysics();
        var ground = AddGround();
        var box = AddBox("Box", new WorldPosition(0, -0.5, 0), 0.5);
        Play();
        Frame(FrameSeconds);
        var from = new WorldPosition(0, -10, 0);

        var metBox = _physics.Query().RayCast(from, Vector3F.UnitY, 20, out var first);
        var metGround = _physics.Query().Except(box).RayCast(from, Vector3F.UnitY, 20, out var past);
        var hits = new EntityRayHit[4];
        var count = _physics.Query().RayCast(from, Vector3F.UnitY, 20, hits);

        Assert.Multiple(() =>
        {
            Assert.That(metBox, Is.True);
            Assert.That(first.Entity, Is.SameAs(box));
            Assert.That(first.Collider, Is.SameAs(box.GetComponent<BoxCollider>()));
            Assert.That(first.Distance, Is.EqualTo(9).Within(0.02f));
            Assert.That(metGround, Is.True);
            Assert.That(past.Entity, Is.SameAs(ground));
            Assert.That(past.Distance, Is.EqualTo(10).Within(0.02f));
            Assert.That(count, Is.EqualTo(2));
            Assert.That((Entity[])[hits[0].Entity, hits[1].Entity], Is.EqualTo((Entity[])[box, ground]));
        });
    }

    // A shelf over the ground, a part of its body: both met when each part is asked for, the nearest alone otherwise.
    [TestCase(false, 1)]
    [TestCase(true, 2)]
    public void ARayAskedForEachPart_MeetsEveryColliderOfABody(bool eachPart, int expected)
    {
        UseSteppedPhysics();
        var ground = AddGround();
        var shelf = new Entity(null, "Shelf");
        shelf.Transform.Position = new WorldPosition(0, -4, 0);
        shelf.AddComponent(new BoxCollider { Size = new Vector3F(1) });
        _world.EntityManager.AddEntity(shelf, _world.MainScene);
        _world.EntityManager.SetOwner(shelf, ground);
        Settle();
        Play();
        Frame(FrameSeconds);
        var hits = new EntityRayHit[4];

        var count = _physics.RayCast(new WorldPosition(0, -10, 0), Vector3F.UnitY, 20, hits,
            new EntityQueryFilter { MeetsEachPart = eachPart });

        Collider[] colliders = [shelf.GetComponent<BoxCollider>(), ground.GetComponent<BoxCollider>()];
        Assert.That(hits[..count].Select(hit => hit.Collider), Is.EqualTo(colliders[..expected]));
    }

    // A cart of two boxes under it: the ray meets the cart, by the collider of the box it struck.
    [Test]
    public void ARayMeetingAPart_TellsTheBodysEntityAndThePartsCollider()
    {
        UseSteppedPhysics();
        var cart = new Entity(null, "Cart");
        cart.AddComponent(new RigidBody { Kind = BodyKind.Static });
        AddPart(cart, "Left", new WorldPosition(-1, 0, 0), new Vector3<double>(0.5));
        var right = AddPart(cart, "Right", new WorldPosition(1, 0, 0), new Vector3<double>(0.5));
        _world.EntityManager.AddEntity(cart, _world.MainScene);
        Settle();
        Play();
        Frame(FrameSeconds);

        var met = _physics.RayCast(new WorldPosition(1, -10, 0), Vector3F.UnitY, 20, out var hit);

        Assert.Multiple(() =>
        {
            Assert.That(met, Is.True);
            Assert.That(hit.Entity, Is.SameAs(cart));
            Assert.That(hit.Collider, Is.SameAs(right.GetComponent<BoxCollider>()));
        });
    }

    // The collider swapped for one alike during the game: the same shape, the new collider told.
    [Test]
    public void AColliderSwappedForOneAlike_IsTheOneTold()
    {
        UseSteppedPhysics();
        var box = MakeBox("Box", new WorldPosition(0, -0.5, 0), 0.5);
        box.GetComponent<RigidBody>().Kind = BodyKind.Static;
        _world.EntityManager.AddEntity(box, _world.MainScene);
        Settle();
        Play();
        Frame(FrameSeconds);

        box.RemoveComponent<BoxCollider>();
        var swapped = new BoxCollider { Size = new Vector3F(1) };
        box.AddComponent(swapped);
        Settle();
        Frames(0.1);
        _physics.RayCast(new WorldPosition(0, -10, 0), Vector3F.UnitY, 20, out var hit);

        Assert.That(hit.Collider, Is.SameAs(swapped));
    }

    [Test]
    public void AnOverlap_TellsTheEntitiesWhoseBodiesItTouches()
    {
        UseSteppedPhysics();
        AddGround();
        var box = AddBox("Box", new WorldPosition(0, -0.5, 0), 0.5);
        var far = AddBox("Far", new WorldPosition(5, -0.5, 0), 0.5);
        Play();
        Frame(FrameSeconds);

        var touched = new Entity[4];
        var count = _physics.Query().Overlap(new SphereCollisionShape(0.3f),
            new Pose(new WorldPosition(0, -0.5, 0), QuaternionF.Identity), touched);

        Assert.That(touched[..count], Is.EqualTo((Entity[])[box]));
        Assert.That(touched, Does.Not.Contain(far));
    }

    // A box landing, then taken out: its touch of the ground begins, then ends, both told by the entities.
    [Test]
    public void ABoxLandingAndTakenOut_IsToldToBeginAndEndTouchingTheGround()
    {
        UseSteppedPhysics();
        var ground = AddGround();
        var box = AddBox("Box", new WorldPosition(0, -1.5, 0), 0.5);
        Play();
        var told = new List<EntityContactEventArgs>();
        for (var frame = 0; frame < 60; frame++)
        {
            Frame(FrameSeconds);
            told.AddRange(_physics.Contacts.ToArray());
        }

        _world.EntityManager.RemoveEntity(box);
        Settle();
        Frame(FrameSeconds);
        told.AddRange(_physics.Contacts.ToArray());

        var began = told.Find(contact => contact.Change == ContactChange.Began);
        var ended = told.Find(contact => contact.Change == ContactChange.Ended);
        Assert.Multiple(() =>
        {
            Assert.That(began.Involves(box, out var other) && other == ground, Is.True);
            Assert.That(began.Involves(box, out _) && began.ApproachSpeed > 3, Is.True, "fell a meter: 4.4 m/s");
            Assert.That((Collider[])[began.FirstCollider, began.SecondCollider],
                Is.EquivalentTo((Collider[])[box.GetComponent<BoxCollider>(), ground.GetComponent<BoxCollider>()]));
            Assert.That(ended.Involves(box, out var left) && left == ground, Is.True);
        });
    }

    // A cart resting on two boxes loses one: the touch of the box taken off ends, told by its own collider.
    [Test]
    public void APartTakenOffARestingBody_EndsItsTouch_ToldByItsCollider()
    {
        UseSteppedPhysics();
        AddGround();
        var cart = new Entity(null, "Cart");
        cart.Transform.Position = new WorldPosition(0, -0.5, 0);
        cart.AddComponent(new RigidBody());
        var left = AddPart(cart, "Left", new WorldPosition(-1, 0, 0), new Vector3<double>(0.5));
        AddPart(cart, "Right", new WorldPosition(1, 0, 0), new Vector3<double>(0.5));
        _world.EntityManager.AddEntity(cart, _world.MainScene);
        Settle();
        Play();
        Frames(0.5);
        var leftCollider = left.GetComponent<BoxCollider>();

        _world.EntityManager.RemoveEntity(left);
        Settle();
        var told = new List<EntityContactEventArgs>();
        for (var frame = 0; frame < 3; frame++)
        {
            Frame(FrameSeconds);
            told.AddRange(_physics.Contacts.ToArray());
        }

        Assert.That(told.Exists(contact => contact.Change == ContactChange.Ended
                                           && (contact.FirstCollider == leftCollider
                                               || contact.SecondCollider == leftCollider)), Is.True);
    }

    [Test]
    public void ABodysChain_PushesAndReadsAsItsMethodsDo()
    {
        UseSteppedPhysics();
        AddGround();
        var box = AddBox("Box", new WorldPosition(0, -0.5, 0), 0.5);
        Play();
        Frames(0.5);

        var body = _physics.Body(box).SetLinearVelocity(new Vector3F(2, 0, 0)).ApplyImpulse(new Vector3F(0, 0, 1000));
        Frame(FrameSeconds);

        var mass = body.Mass;
        var velocity = _physics.Body(box).LinearVelocity;
        Assert.Multiple(() =>
        {
            Assert.That(mass, Is.EqualTo(1000).Within(1));
            Assert.That(velocity.X, Is.EqualTo(2).Within(0.2f));
            Assert.That(velocity.Z, Is.EqualTo(1).Within(0.1f));
            Assert.That(_physics.Body(box).IsSleeping, Is.False);
        });
    }

    [Test]
    public void OnlyAKinematicBody_IsMovedAsKinematic()
    {
        UseSteppedPhysics();
        var box = AddBox("Box", new WorldPosition(0, -3, 0), 0.5);
        var lift = MakeBox("Lift", new WorldPosition(5, -3, 0), 0.5);
        lift.GetComponent<RigidBody>().Kind = BodyKind.Kinematic;
        _world.EntityManager.AddEntity(lift, _world.MainScene);
        Settle();
        Play();
        Frame(FrameSeconds);

        _physics.Body(lift).MoveKinematic(new Pose(new WorldPosition(5, -4, 0), QuaternionF.Identity));
        Frames(0.1);

        Assert.That(lift.Transform.Position.Y, Is.EqualTo(-4).Within(1e-3));
        Assert.Throws<InvalidOperationException>(() =>
            _physics.MoveKinematic(box, new Pose(WorldPosition.Zero, QuaternionF.Identity)));
    }

    // A blast beside a box resting on the ground pushes it away; another past the radius stays.
    [Test]
    public void TheWorldsChain_BlastsTheBodiesNear()
    {
        UseSteppedPhysics();
        AddGround();
        var near = AddBox("Near", new WorldPosition(2, -0.5, 0), 0.5);
        var far = AddBox("Far", new WorldPosition(20, -0.5, 0), 0.5);
        Play();
        Frames(0.5);

        _physics.World().ApplyRadialImpulse(new WorldPosition(0, -0.5, 0), radius: 10, strength: 5000);
        Frame(FrameSeconds);

        Assert.Multiple(() =>
        {
            Assert.That(_physics.GetLinearVelocity(near).X, Is.GreaterThan(3));
            Assert.That(_physics.GetLinearVelocity(far).Length(), Is.LessThan(0.05f));
        });
    }

    [Test]
    public void WithNoGame_QueriesMeetNothing_AndTheWorldIsNotActedOn()
    {
        UseSteppedPhysics();
        AddBox("Box", new WorldPosition(0, -0.5, 0), 0.5);

        var met = _physics.Query().RayCast(new WorldPosition(0, -10, 0), Vector3F.UnitY, 20, out _);

        Assert.Multiple(() =>
        {
            Assert.That(met, Is.False);
            Assert.That(_physics.Contacts.IsEmpty, Is.True);
            Assert.Throws<InvalidOperationException>(() => _physics.World().ApplyRadialImpulse(WorldPosition.Zero, 1, 1));
            Assert.Throws<InvalidOperationException>(() => _physics.Find());
        });
    }

    // Two boxes on the ground: a search near one tells its entity, by a loop and by the query syntax, and acts on none.
    [Test]
    public void AFind_TellsTheEntitiesFound_AndOnlyReads()
    {
        UseSteppedPhysics();
        AddGround();
        var box = AddBox("Box", new WorldPosition(0, -0.5, 0), 0.5);
        AddBox("Far", new WorldPosition(10, -0.5, 0), 0.5);
        Play();
        Frame(FrameSeconds);
        var near = new BoundingSphere<double>(new Vector3<double>(0, -0.5, 0), 2);

        var found = new List<Entity>();
        foreach (var body in _physics.Find().Dynamic().Within(near))
        {
            found.Add(body.Entity);
        }

        var selected = new List<Entity>();
        foreach (var entity in from body in _physics.Find().Within(near) where body.Kind == BodyKind.Dynamic
                 select body.Entity)
        {
            selected.Add(entity);
        }

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.EqualTo((Entity[])[box]));
            Assert.That(selected, Is.EqualTo((Entity[])[box]));
            Assert.Throws<InvalidOperationException>(() => _physics.Find().RemoveBodies());
            Assert.That(_physics.Moves(box), Is.True);
        });
    }

    // A physics processor derived from the engine's, attached in its place, holding a box still at every step through a
    // step hook: the box hangs in the air, the processor told of the game's start, frames and stop.
    [Test]
    public void AProcessorOfTheGamesOwn_LaysOutAndHooksTheSteps()
    {
        var service = new PhysicsService(_world, stepsOnOwnThread: false);
        var box = MakeBox("Box", new WorldPosition(0, -3, 0), 0.5);
        var hovering = new HoveringProcessor(box);
        service.AttachProcessor(hovering);
        _physics = service;
        _world.AddService(service);
        _world.EntityManager.AddEntity(box, _world.MainScene);
        Settle();
        Play();
        Frames(1);

        var height = box.Transform.Position.Y;
        _run.Stop();
        _run = null;

        Assert.Multiple(() =>
        {
            Assert.That(height, Is.EqualTo(-3).Within(1e-3), "held up, not fallen");
            Assert.That(hovering.Starts, Is.EqualTo(1));
            Assert.That(hovering.Frames, Is.EqualTo(60));
            Assert.That(hovering.Stops, Is.EqualTo(1));
        });
    }

    // A game's processor attached beside the engine's, which would lay every body out twice, is refused as it is
    // attached: the engine's lays the game out alone, the box falls.
    [Test]
    public void AProcessorBesideTheEngines_IsRefusedOnAttach()
    {
        UseSteppedPhysics();
        var service = (PhysicsService)_physics;
        var box = MakeBox("Box", new WorldPosition(0, -3, 0), 0.5);
        var hovering = new HoveringProcessor(box);

        Assert.That(() => service.AttachProcessor(hovering), Throws.InvalidOperationException);
        _world.EntityManager.AddEntity(box, _world.MainScene);
        Settle();
        Play();
        Frames(0.2);

        Assert.Multiple(() =>
        {
            Assert.That(service.Processors, Does.Not.Contain(hovering));
            Assert.That(hovering.Starts, Is.Zero);
            Assert.That(box.Transform.Position.Y, Is.GreaterThan(-3 + 0.05), "fallen");
        });
    }

    // Attached while the game plays, the processor lays the scene out at once: the box falls from then on.
    [Test]
    public void AProcessorAttachedDuringTheGame_LaysTheSceneOutAtOnce()
    {
        var service = new PhysicsService(_world, stepsOnOwnThread: false);
        _physics = service;
        _world.AddService(service);
        var box = AddBox("Box", new WorldPosition(0, -3, 0), 0.5);
        Play();
        Frames(0.2);
        var movedBefore = _physics.Moves(box);

        service.AttachProcessor(new PhysicsProcessor());
        var moves = _physics.Moves(box);
        Frames(0.2);

        Assert.Multiple(() =>
        {
            Assert.That(movedBefore, Is.False);
            Assert.That(moves, Is.True);
            Assert.That(box.Transform.Position.Y, Is.GreaterThan(-3 + 0.05), "fallen");
        });
    }

    // With no physics processor nothing moves: a box stays where it is, and the game's code is told it is not moved.
    [Test]
    public void WithNoProcessor_NothingMoves()
    {
        var service = new PhysicsService(_world, stepsOnOwnThread: false);
        _physics = service;
        _world.AddService(service);
        var box = AddBox("Box", new WorldPosition(0, -3, 0), 0.5);
        Play();
        Frames(1);

        Assert.Multiple(() =>
        {
            Assert.That(box.Transform.Position.Y, Is.EqualTo(-3).Within(1e-9));
            Assert.That(_physics.Moves(box), Is.False);
            Assert.That(() => _physics.ApplyImpulse(box, Vector3F.UnitX), Throws.ArgumentException);
        });
    }

    // Detached while the game plays, the processor takes its bodies out: a ray finds the box no more, and it falls no
    // further.
    [Test]
    public void AProcessorDetachedDuringTheGame_TakesItsBodiesOut()
    {
        var processor = new PhysicsProcessor();
        var service = new PhysicsService(_world, stepsOnOwnThread: false);
        service.AttachProcessor(processor);
        _physics = service;
        _world.AddService(service);
        var box = AddBox("Box", new WorldPosition(0, -3, 0), 0.5);
        Play();
        Frames(0.2);
        var moved = _physics.Moves(box);

        service.DetachProcessor(processor);
        var height = box.Transform.Position.Y;
        Frames(0.2);

        Assert.Multiple(() =>
        {
            Assert.That(moved, Is.True);
            Assert.That(_physics.Moves(box), Is.False);
            Assert.That(box.Transform.Position.Y, Is.EqualTo(height));
            Assert.That(_physics.RayCast(new WorldPosition(0, -10, 0), Vector3F.UnitY, 20f, out _), Is.False);
        });
    }

    // A processor attached beside the main one reads the frame the main one left: the box where it was stood.
    [Test]
    public void AProcessorAttached_ReadsAfterTheMainOne()
    {
        UseSteppedPhysics();
        AddGround();
        var box = AddBox("Box", new WorldPosition(0, -3, 0), 0.5);
        var reading = new PlaceReadingProcessor(box);
        ((PhysicsService)_physics).AttachProcessor(reading);
        Play();

        Frames(0.3);

        Assert.That(reading.LastHeight, Is.EqualTo(box.Transform.Position.Y));
        Assert.That(reading.LastHeight, Is.GreaterThan(-3), "the box fell this far, read in the same frame");
    }

    [Test]
    public void QueriesAndContactsWhileTheGamePlays_DoNotAllocate()
    {
        UseSteppedPhysics();
        var ground = AddGround();
        AddBox("Box", new WorldPosition(0, -0.5, 0), 0.5);
        Play();
        var hits = new EntityRayHit[100];
        var touched = new Entity[100];
        var sphere = new SphereCollisionShape(0.3f);
        var pose = new Pose(new WorldPosition(0, -0.5, 0), QuaternionF.Identity);
        var from = new WorldPosition(0, -10, 0);
        for (var warmUp = 0; warmUp < 30; warmUp++)
        {
            Query();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var round = 0; round < 100; round++)
        {
            Query();
        }

        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);

        void Query()
        {
            _physics.Query().Except(ground).RayCast(from, Vector3F.UnitY, 20, out _);
            _physics.Query().RayCast(from, Vector3F.UnitY, 20, hits);
            _physics.Query().Overlap(sphere, pose, touched);
            foreach (var contact in _physics.Contacts)
            {
                contact.Involves(ground, out _);
            }
        }
    }
}
