using System;
using Adamantium.DarkMatter;
using Adamantium.DarkMatter.Shapes;
using Adamantium.Mathematics;

namespace Adamantium.ECS.Physics;

/// <summary>The physics of a game: moves the entities with a <see cref="ECS.Components.RigidBody"/> while it plays, on a
/// thread of its own, and takes the game's pushes, queries and readings - the one way the game's code works with the
/// physics. Down is +Y in the engine's world, so gravity is too.</summary>
public interface IPhysicsService : IGameService
{
    /// <summary>How the next game's physics steps and solves; a game playing keeps those it started with, and ones set
    /// during it go back when it stops. Their gravity is not used: <see cref="Gravity"/> is; with a <see cref="Project"/>,
    /// the project's settings are used instead (<see cref="ProjectPhysics.ToSettings"/>).</summary>
    PhysicsSettings Settings { get; set; }

    /// <summary>The pull every dynamic body out of reach of a gravity source
    /// (<see cref="ECS.Components.IGravitySource"/>) feels while the game plays, in meters per second squared - the
    /// scene's own as a game starts in a scene with one (<see cref="SceneEnvironment.HasOwnGravity"/>), else the
    /// <see cref="Project"/>'s with one; set during a game, it goes back when the game stops.</summary>
    Vector3F Gravity { get; set; }

    /// <summary>The game project's physics - its layers, which collide, its gravity and how it steps - taken as the
    /// next game starts; null for the defaults, the default layer alone. Changed only while no game plays.</summary>
    ProjectPhysics Project { get; set; }

    /// <summary>What the last step of the game's physics did.</summary>
    StepStatistics LastStep { get; }

    /// <summary>The colliders that began or stopped touching, and the triggers entered or left, by the steps of this
    /// frame; empty while no game plays.</summary>
    ReadOnlySpan<EntityContactEventArgs> Contacts { get; }

    /// <summary>Whether the physics moves <paramref name="entity"/> in the game playing.</summary>
    bool Moves(Entity entity);

    /// <summary>Stands what the physics moves in reach of a gravity source
    /// (<see cref="ECS.Components.IGravitySource"/>) by it where it is now: for what moves the sources ahead of the
    /// physics' own update, so the rest of the frame does not see them apart. Nothing while no game plays or no source
    /// moved.</summary>
    void FollowGravitySources();

    /// <summary><paramref name="entity"/>'s body as a chain of its actions and readings.</summary>
    EntityBodyActions Body(Entity entity) => new(this, entity);

    /// <summary>A query told link by link: its filter, then the ray, cast or overlap that answers it.</summary>
    EntityQuery Query() => new(this, default);

    /// <summary>The physics world's own actions as one chain.</summary>
    PhysicsWorldActions World() => new(this);

    /// <summary>The bodies the last step read, found by what they are and where they stand, each's entity by
    /// <c>body.Entity</c> (<see cref="BodyViewEntity"/>). The search only reads: an entity found is acted on through
    /// <see cref="Body"/>. Refused while no game plays.</summary>
    BodyFinder<AnyBody> Find();

    /// <summary>The layer of the game playing named <paramref name="name"/>, one of <see cref="Project"/>'s or the
    /// default one ("Default"), for a query's <see cref="EntityQuery.OnLayers"/>; refused for one there is none of, and
    /// while no game plays.</summary>
    Layer FindLayer(string name);

    /// <summary>The layer of the game playing named <paramref name="name"/>; false where there is none, or no game plays.</summary>
    bool TryFindLayer(string name, out Layer layer);

    /// <summary>The layer named <paramref name="name"/>, made for the game playing alone where <see cref="Project"/>
    /// names none; one made collides with every other, and with itself if <paramref name="collidesWithItself"/>. One
    /// there already stays as it is. False where all layers are named, or no game plays.</summary>
    bool TryDefineLayer(string name, bool collidesWithItself, out Layer layer);

    /// <summary>The velocity of <paramref name="entity"/>'s body as the last step left it, in meters per second.</summary>
    Vector3F GetLinearVelocity(Entity entity);

    /// <summary>The spin of <paramref name="entity"/>'s body as the last step left it, in radians per second.</summary>
    Vector3F GetAngularVelocity(Entity entity);

    /// <summary>The mass of <paramref name="entity"/>'s body as the physics weighed it, in kilograms.</summary>
    float GetMass(Entity entity);

    /// <summary>Whether <paramref name="entity"/>'s body was asleep after the last step.</summary>
    bool IsSleeping(Entity entity);

    /// <summary>Sets the velocity of <paramref name="entity"/>'s dynamic or kinematic body from the next step.</summary>
    void SetLinearVelocity(Entity entity, Vector3F velocity);

    /// <summary>Sets the spin of <paramref name="entity"/>'s dynamic or kinematic body from the next step.</summary>
    void SetAngularVelocity(Entity entity, Vector3F velocity);

    /// <summary>Sets the force, in newtons, pushing the center of <paramref name="entity"/>'s dynamic body at every
    /// step until it is set again; zero ends it. One too strong for the body ends it too, logged once per body.</summary>
    void SetForce(Entity entity, Vector3F force);

    /// <summary>Sets the torque, in newton meters, turning <paramref name="entity"/>'s dynamic body at every step until
    /// it is set again; zero ends it.</summary>
    void SetTorque(Entity entity, Vector3F torque);

    /// <summary>Strikes the center of <paramref name="entity"/>'s dynamic body at the next step, in newton seconds.
    /// </summary>
    void ApplyImpulse(Entity entity, Vector3F impulse);

    /// <summary>Strikes <paramref name="entity"/>'s dynamic body at <paramref name="point"/> of the world at the next
    /// step, in newton seconds.</summary>
    void ApplyImpulse(Entity entity, Vector3F impulse, WorldPosition point);

    /// <summary>Spins <paramref name="entity"/>'s dynamic body at the next step, in newton meter seconds.</summary>
    void ApplyAngularImpulse(Entity entity, Vector3F impulse);

    /// <summary>Moves <paramref name="entity"/>'s kinematic body to <paramref name="pose"/> over the next step, pushing
    /// what it meets; it stops there unless moved again.</summary>
    void MoveKinematic(Entity entity, in Pose pose);

    /// <summary>Wakes <paramref name="entity"/>'s body and everything asleep with it.</summary>
    void WakeUp(Entity entity);

    /// <summary>Wakes every body asleep whose center of mass is within <paramref name="area"/>, and what sleeps with
    /// it.</summary>
    void WakeUp(in BoundingBox<double> area);

    /// <summary>Whether the physics moves <paramref name="entity"/> in the game playing, and its body there: for code
    /// that works on the simulation itself, a step hook (<see cref="AddStepHook"/>). False while no game plays. A body
    /// made anew - its entity disabled and enabled, its rigid body changed - has a new id: found again each frame, not
    /// remembered from the start.</summary>
    bool TryFindBody(Entity entity, out BodyId body);

    /// <summary>The frame of reference what a gravity source pulls stands in; false while it has none.</summary>
    bool TryFindFrame(Entity source, out ReferenceFrame frame);

    /// <summary>Has <paramref name="hook"/> told of each step of the game playing, before the step is solved, on the
    /// thread that steps (<see cref="IStepHook"/>): what pushes the bodies by rules of its own, a vehicle's wheels say.
    /// It goes with the game's simulation when the game stops; added from the world's thread, it is first told of the
    /// step after the frame's.</summary>
    /// <exception cref="InvalidOperationException">No game plays.</exception>
    void AddStepHook(IStepHook hook);

    /// <summary>Tells <paramref name="hook"/> of no step more; nothing while no game plays.</summary>
    void RemoveStepHook(IStepHook hook);

    /// <summary>An explosion: <see cref="PhysicsSimulation.ApplyRadialImpulse"/>.</summary>
    void ApplyRadialImpulse(WorldPosition center, float radius, float strength);

    /// <summary>Where a ray from <paramref name="origin"/> along <paramref name="direction"/> first meets a body within
    /// <paramref name="maxDistance"/> meters, as the last step left them; none while no game plays.</summary>
    bool RayCast(WorldPosition origin, Vector3F direction, float maxDistance, out EntityRayHit hit,
        in EntityQueryFilter filter = default);

    /// <summary>Writes into <paramref name="hits"/> every body the ray meets, or each collider of it if the filter asks, nearest first - the nearest as many as fit - and gives how many it wrote.</summary>
    int RayCast(WorldPosition origin, Vector3F direction, float maxDistance, Span<EntityRayHit> hits,
        in EntityQueryFilter filter = default);

    /// <summary>The first body <paramref name="shape"/> meets moved by <paramref name="translation"/> without turning;
    /// none while no game plays.</summary>
    bool CastShape(CollisionShape shape, in Pose pose, Vector3F translation, out EntityShapeHit hit,
        in EntityQueryFilter filter = default);

    /// <summary>Writes into <paramref name="entities"/> those whose bodies share a point with <paramref name="shape"/>
    /// standing at <paramref name="pose"/> - as many as fit - and gives how many it wrote.</summary>
    int Overlap(CollisionShape shape, in Pose pose, Span<Entity> entities, in EntityQueryFilter filter = default);
}
