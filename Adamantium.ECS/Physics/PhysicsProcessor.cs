using System;
using System.Collections.Generic;
using System.IO;
using Adamantium.DarkMatter;
using Adamantium.DarkMatter.Shapes;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.ECS.Physics;

/// <summary>The work of a game's physics, attached to its <see cref="PhysicsService"/>: the scene's rigid bodies,
/// colliders and joints laid out as bodies and joints of the service's simulation and followed as the scene changes, and
/// the entities stood where it draws them each frame - the service runs it around its steps. One derived from it may do
/// more in <see cref="OnStarted"/>, <see cref="BeforeSteps"/>, <see cref="AfterSteps"/> and <see cref="OnStopped"/>.
/// </summary>
public partial class PhysicsProcessor : EntityProcessor<PhysicsService>, IGameProcessor
{
    private readonly List<PhysicsBodyLink> _links = [];
    private readonly Dictionary<Entity, int> _keys = new();
    // The links of bodies that move: their entities are stood where the simulation draws them.
    private readonly List<PhysicsBodyLink> _movers = [];
    private readonly List<PhysicsBodyLink> _placing = [];
    private readonly HashSet<int> _toldOfRefusal = [];
    // The entities whose mesh colliders on dynamic bodies were already said in the log, by id, so a body made again does
    // not say it each time and a gone entity is not held.
    private readonly HashSet<UInt128> _toldOfDynamicMesh = [];
    // Likewise the skewed entities whose round colliders were said to be left out.
    private readonly HashSet<UInt128> _toldOfSkewedRound = [];
    private readonly List<BodyPart> _shapeParts = [];
    private readonly CarriedShapeCache _carriedShapes = new();
    private readonly List<int> _freeKeys = [];
    // Rigid bodies the physics could not make, tried again once what they are made of changes.
    private readonly Dictionary<Entity, BodyParts> _refused = new();
    private readonly List<Entity> _gone = [];
    private readonly Dictionary<string, PhysicsMaterial?> _materials = new();
    private readonly HashSet<string> _toldOfLayers = [];

    private PhysicsSimulation _simulation;
    private Scene _scene;
    private IAssetService _assets;
    private long _lookNumber;

    // How far over its subject or itself a camera's ground is looked for from, and how far down.
    private const double GroundSearchLift = 0.5;
    private const float GroundSearchDepth = 1_000f;

    /// <summary>The simulation of the game playing; null while none plays.</summary>
    protected PhysicsSimulation Simulation => _simulation;

    /// <summary>The scene of the game playing; null while none plays.</summary>
    protected Scene Scene => _scene;

    /// <summary>The body of <paramref name="entity"/>; one given a rigid body this frame is made now, so the game can
    /// push it at once. Throws for one the physics does not move. A body made anew - disabled and enabled, refused and
    /// taken - has a new id: found again each frame, in <see cref="BeforeSteps"/>, not stored from the start.</summary>
    protected internal BodyId FindBody(Entity entity) => _links[FindKey(entity)].Id;

    /// <summary>The body of <paramref name="entity"/>, which must be dynamic or kinematic.</summary>
    protected internal BodyId FindMovingBody(Entity entity)
    {
        var key = FindKey(entity);
        if (_links[key].Kind == BodyKind.Static)
            throw new InvalidOperationException($"{entity.Name} is static; the physics does not move it.");

        return _links[key].Id;
    }

    /// <summary>The body of <paramref name="entity"/>, which must be dynamic.</summary>
    protected internal BodyId FindDynamicBody(Entity entity) => FindBodyOfKind(entity, BodyKind.Dynamic, "pushed");

    /// <summary>The body of <paramref name="entity"/>, which must be kinematic.</summary>
    protected internal BodyId FindKinematicBody(Entity entity) =>
        FindBodyOfKind(entity, BodyKind.Kinematic, "moved so");

    /// <summary>Whether the physics moves <paramref name="entity"/>, and its body; see <see cref="FindBody"/>.</summary>
    protected internal bool TryFindBody(Entity entity, out BodyId body)
    {
        body = entity != null && TryFindKey(entity, out var key) ? _links[key].Id : BodyId.None;
        return !body.IsNone;
    }

    /// <summary>The body the physics made of <paramref name="entity"/> by the last look; none for none - nothing is
    /// made, as a query asks it.</summary>
    internal BodyId FindMadeBody(Entity entity) =>
        entity != null && _keys.TryGetValue(entity, out var key) ? _links[key].Id : BodyId.None;

    /// <summary>Whether it lays a game out: from its start to its stop.</summary>
    internal bool PlaysAGame => _simulation != null;

    /// <summary>Lays <paramref name="scene"/> out in its service's simulation as a game starts, physics materials read
    /// through the world's assets.</summary>
    /// <exception cref="InvalidOperationException">It is attached to no physics service, or that one plays no game.
    /// </exception>
    public void Start(Scene scene)
    {
        var service = AssociatedService ?? throw new InvalidOperationException("The physics processor is attached to "
                                                                               + "no physics service.");
        _simulation = service.Simulation ?? throw new InvalidOperationException("Its physics service plays no game.");
        try
        {
            _scene = scene;
            service.EntityWorld.Satellites.TryGet(out _assets);
            FollowBodies();
            OnStarted();
        }
        catch
        {
            // Not told it stops: it lets the game go now.
            LetGo();
            throw;
        }
    }

    /// <summary>Brings the bodies up to the scene before the frame's steps.</summary>
    internal void BeginFrame()
    {
        FollowBodies();
        BeforeSteps();
    }

    /// <summary>Stands the entities where the frame's steps left their bodies.</summary>
    internal void EndFrame()
    {
        MoveEntities();
        TellCamerasTheGround();
        AfterSteps();
    }

    // Each camera orbiting a subject in the game is told the ground straight under it, so it never goes into it: found
    // down from as high as its subject stands, or as itself if higher - under a camera gone into the ground too - the
    // subject's own body passed by.
    internal void TellCamerasTheGround()
    {
        if (_scene == null || AssociatedService is not { } service)
            return;

        foreach (var camera in _scene.Components.Of<Camera>())
        {
            if (!camera.Type.IsThirdPerson() || camera.Subject is not { } subject)
                continue;

            var up = camera.Upward.As<double>();
            var eye = camera.Owner.Transform.WorldPosition;
            var below = Math.Max(Vector3<double>.Dot(subject.Transform.WorldPosition - eye, up), 0) + GroundSearchLift;
            if (service.RayCast(eye + up * below, -camera.Upward, GroundSearchDepth, out var hit,
                    new EntityQueryFilter { Except = subject }))
                camera.TellGround(hit.Point);
        }
    }

    /// <summary>One processor lays the game out: a second would lay each body out twice.</summary>
    public sealed override bool AllowsMultiple => false;

    /// <summary>Takes the game's bodies out of its simulation and lets them go: the game stopping, before its simulation
    /// ends, or the processor detached, its simulation stepping on without them.</summary>
    public void Stop()
    {
        if (_simulation == null)
            return;

        try
        {
            OnStopped();
        }
        finally
        {
            LetGo();
        }
    }

    // Its bodies taken out where the simulation steps on - not where the game ends, its simulation going with them all -,
    // and the game forgotten.
    private void LetGo()
    {
        try
        {
            if (AssociatedService?.State != GameServiceState.Stopping)
            {
                for (var key = 0; key < _links.Count; key++)
                {
                    if (_links[key] is { IsGone: false } link)
                        Forget(link);
                }
            }
        }
        finally
        {
            ForgetGame();
        }
    }

    private void ForgetGame()
    {
        _simulation = null;
        _scene = null;
        _assets = null;
        _materials.Clear();
        _toldOfLayers.Clear();
        _links.Clear();
        _keys.Clear();
        _movers.Clear();
        _placing.Clear();
        _toldOfRefusal.Clear();
        _toldOfDynamicMesh.Clear();
        _toldOfSkewedRound.Clear();
        _carriedShapes.Clear();
        _freeKeys.Clear();
        _refused.Clear();
        ForgetJoints();
        ForgetFrames();
    }

    /// <summary>The scene laid out as the game starts: what a processor derived from this one adds to it - step hooks,
    /// bodies of its own.</summary>
    protected virtual void OnStarted()
    {
    }

    /// <summary>The scene followed, before the frame's steps: forces to set, bodies of its own to bring up.</summary>
    protected virtual void BeforeSteps()
    {
    }

    /// <summary>The entities stood, after the frame's steps: what the steps left to read.</summary>
    protected virtual void AfterSteps()
    {
    }

    /// <summary>The game stopping, its simulation still there: what to let go of.</summary>
    protected virtual void OnStopped()
    {
    }

    // Brings the bodies up to the scene: a rigid body new to it, or on an entity enabled again, is made; one whose
    // entities changed other than by the physics is made anew; one taken off or disabled is taken out.
    private void FollowBodies()
    {
        _lookNumber++;
        FollowFrames();
        foreach (var body in _scene.Components.Of<RigidBody>())
        {
            var entity = body.Owner;
            if (_keys.TryGetValue(entity, out var key))
            {
                var link = _links[key];
                // A second rigid body on one entity is passed over.
                if (link.Parts.SeenInLook == _lookNumber)
                    continue;

                link.Parts.SeenInLook = _lookNumber;
                if (!StaysInSimulation(link))
                    continue;

                if (link.Body != body || link.Parts.HaveChanged() || MustFollowFrame(link))
                    Refresh(link, body);
                else if (link.Parts.HaveAncestorsChanged())
                    FollowParents(link, body);

                continue;
            }

            if (_refused.TryGetValue(entity, out var refused))
            {
                if (refused.SeenInLook == _lookNumber)
                    continue;

                refused.SeenInLook = _lookNumber;
                if (!refused.HaveChanged()
                    && !(refused.WaitsToStand && CanStand(entity, body.Kind, null, out _, out _)))
                    continue;

                _refused.Remove(entity);
            }

            MakeBody(body);
        }

        for (var key = 0; key < _links.Count; key++)
        {
            if (_links[key] is not { } link || link.Parts.SeenInLook == _lookNumber)
                continue;

            Forget(link);
            MarkOwnerStale(link.Entity);
        }

        ForgetRefusalsGone();
        CrossFrames();
        FollowJoints();
    }

    // An entity's own body gone, it may be a part of the body above it now: that body is made anew.
    private void MarkOwnerStale(Entity entity)
    {
        for (var owner = entity.Owner; owner != null; owner = owner.Owner)
        {
            if (_keys.TryGetValue(owner, out var key))
            {
                _links[key].Parts.MarkStale();
                return;
            }

            if (_refused.TryGetValue(owner, out var refused))
            {
                refused.MarkStale();
                return;
            }
        }
    }

    private void ForgetRefusalsGone()
    {
        foreach (var refused in _refused)
        {
            if (refused.Value.SeenInLook != _lookNumber)
                _gone.Add(refused.Key);
        }

        foreach (var entity in _gone)
        {
            _refused.Remove(entity);
            MarkOwnerStale(entity);
        }

        _gone.Clear();
    }

    // What the simulation told of the body at the last read: one it would not take is left, and tried again once
    // what it is made of changes; a change it would not do is said once, the body left as it was.
    private bool StaysInSimulation(PhysicsBodyLink link)
    {
        var status = _simulation.StatusOf(link.Id);
        if (status == PhysicsStatus.Refused)
        {
            Log.Logger.Warning("The rigid body of {Entity} cannot be added; the physics leaves it until it changes: "
                               + "{Reason}", link.Name, _simulation.RefusalOf(link.Id));
            Forget(link);
            _refused[link.Entity] = link.Parts;
            return false;
        }

        if (_simulation.RefusalOf(link.Id) is { } refusal && _toldOfRefusal.Add(link.Key))
            Log.Logger.Warning("The physics could not change the body of {Entity} so: {Reason}", link.Name, refusal);

        return true;
    }

    // The body brought up to its entities as they are now, where it stands, its contacts intact: put where it was moved
    // by hand, given its new kind, shape and settings; left as it is when none changed - the entity selected, say.
    private void Refresh(PhysicsBodyLink link, RigidBody body)
    {
        var parts = new BodyParts { SeenInLook = _lookNumber };
        // One moved by hand out of its frame goes over to another with the rest (CrossFrames).
        var frame = body.Kind == BodyKind.Static || link.Kind == BodyKind.Static
            ? FindFrameFor(link.Entity, body.Kind)
            : link.Frame;
        var layout = LayOut(body, parts, frame, out var parentWorld);
        var entity = link.Entity;
        if (layout == null)
        {
            _carriedShapes.GiveBack(parts.CarriedShapes);
            Forget(link);
            _refused[entity] = parts;
            return;
        }

        ReplaceUnusableSettings(layout, link.Made);
        // Made dynamic with nothing to weigh it by, it cannot be: left until it is given a weight.
        if (layout.Kind == BodyKind.Dynamic && !IsWeight(layout.Mass, layout.Density))
        {
            Log.Logger.Warning("The dynamic body of {Entity} has no mass and no density; the physics leaves it until it "
                               + "has one", entity.Name);
            _carriedShapes.GiveBack(parts.CarriedShapes);
            Forget(link);
            _refused[entity] = parts;
            return;
        }

        // Hung elsewhere in the tree: the same body, followed by a link of its new place.
        if ((entity.Owner != null) != link.IsParented || CountDepth(entity) != link.Depth)
        {
            var transform = entity.Transform;
            var keepsPose = link.Kind != BodyKind.Static && body.Kind != BodyKind.Static
                            && transform.Position == link.WrittenPosition && transform.Rotation == link.WrittenRotation;
            Rehang(link, body, parts, layout, frame, parentWorld, keepsPose);
            return;
        }

        var changesShape = !ShapeLikeness.AreAlike(link.Parts.ShapeParts, parts.ShapeParts);
        var changesSettings = !HasSameSettings(link.Made, layout);
        var changesKind = link.Kind != layout.Kind;
        // A kind changed starts from rest where the entity is drawn, not where the physics' last step left it.
        var moves = WasMovedByHand(link, layout) || changesKind || frame != link.Frame;
        if (changesShape)
        {
            // After the new parts took their hull and mesh shapes, so the ones both use are not made again.
            _carriedShapes.GiveBack(link.Parts.CarriedShapes);
        }
        else
        {
            ReuseShapes(link, parts, layout);
        }

        var before = link.Made;
        link.Parts = parts;
        link.Body = body;
        link.Frame = frame;
        if (changesKind)
            ChangeKind(link, layout.Kind);

        // A moving body's is what it was last stood under, for MoveEntities to see its parent move.
        if (link.Kind == BodyKind.Static)
            link.ParentWorld = parentWorld;

        if (changesShape || changesSettings || moves)
            ChangeBody(link, before, layout, changesShape, changesSettings, moves);
    }

    // Its body hung under another, or under none: followed anew from its new place, the same body of the simulation.
    private void Rehang(PhysicsBodyLink previous, RigidBody body, BodyParts parts, BodyLayout layout,
        PhysicsFrameLink frame, Matrix4x4<double> parentWorld, bool keepsPose)
    {
        var changesShape = !ShapeLikeness.AreAlike(previous.Parts.ShapeParts, parts.ShapeParts);
        var changesSettings = !HasSameSettings(previous.Made, layout);
        if (!changesShape)
            ReuseShapes(previous, parts, layout);

        Retire(previous);
        // Its entity left where its own transform puts it under the new parent: stood back where the body stands.
        var link = new PhysicsBodyLink(body, parts, layout, previous.Key, CountDepth(body.Owner))
        {
            Id = previous.Id, Frame = frame, ParentWorld = parentWorld, PlacedPose = previous.PlacedPose,
            MustPlace = keepsPose
        };
        _links[link.Key] = link;
        if (link.Kind != BodyKind.Static)
            _movers.Add(link);

        // A kind changed starts from rest where the body was last drawn, as in Refresh; its entity is stood back there.
        var changesKind = previous.Made.Kind != layout.Kind;
        ChangeBody(link, previous.Made, layout, changesShape, changesSettings, !keepsPose || changesKind,
            keepsPose ? previous.PlacedPose : null);
    }

    // The body keeps the shapes it has, its link's parts handed to parts: compared with them later, so changes too
    // small to count each time add up, and holding the hull and mesh shapes it uses - the link lets go of none.
    private void ReuseShapes(PhysicsBodyLink link, BodyParts parts, BodyLayout layout)
    {
        _carriedShapes.GiveBack(parts.CarriedShapes);
        parts.CarriedShapes.AddRange(link.Parts.CarriedShapes);
        link.Parts.CarriedShapes.Clear();
        parts.ShapeParts = link.Parts.ShapeParts;
        layout.Parts = link.Made.Parts;
    }

    // Only a body that moves is stood where the simulation draws it.
    private void ChangeKind(PhysicsBodyLink link, BodyKind kind)
    {
        if (link.Kind != BodyKind.Static)
            _movers.Remove(link);

        link.Kind = kind;
        if (kind != BodyKind.Static)
            _movers.Add(link);
    }

    // A parent above a static body changed: brought up to it only when the parents now stand elsewhere, not for a
    // child hung under one of them.
    private void FollowParents(PhysicsBodyLink link, RigidBody body)
    {
        link.Parts.RereadAncestors();
        if (StandInFrame(link.Entity.Owner, link.Frame, true) != link.ParentWorld)
            Refresh(link, body);
    }

    // A setting the body cannot have - typed halfway: cleared, a lone minus - is not sent to be refused: the body keeps
    // the one it has until one it can have is given. A dynamic body staying dynamic needs a mass or a density: it keeps
    // the weight it has.
    private static void ReplaceUnusableSettings(BodyLayout layout, BodyLayout made)
    {
        if (!IsAmount(layout.LinearDamping))
            layout.LinearDamping = made.LinearDamping;

        if (!IsAmount(layout.AngularDamping))
            layout.AngularDamping = made.AngularDamping;

        if (!float.IsFinite(layout.GravityScale))
            layout.GravityScale = made.GravityScale;

        if (layout.Kind == BodyKind.Dynamic && made.Kind == BodyKind.Dynamic
            && !IsWeight(layout.Mass, layout.Density))
        {
            layout.Mass = made.Mass;
            layout.Density = made.Density;
        }

        if (layout.CenterOfMass is { } center
            && !(float.IsFinite(center.X) && float.IsFinite(center.Y) && float.IsFinite(center.Z)))
            layout.CenterOfMass = made.CenterOfMass;
    }

    private static bool IsAmount(float value) => float.IsFinite(value) && value >= 0;

    // What a dynamic body can be weighed by: a mass, or a density when the mass is zero.
    private static bool IsWeight(float mass, float density) =>
        IsAmount(mass) && IsAmount(density) && (mass > 0 || density > 0);

    // A weight counts only for a dynamic body: one that is not moves nothing by it.
    private static bool HasSameSettings(BodyLayout made, BodyLayout layout) =>
        made.Kind == layout.Kind
        && (layout.Kind != BodyKind.Dynamic || made.IsWeighedAs(layout))
        && made.Material == layout.Material && made.Layer == layout.Layer
        && made.LinearDamping == layout.LinearDamping && made.AngularDamping == layout.AngularDamping
        && made.GravityScale == layout.GravityScale && made.CanSleep == layout.CanSleep;

    // A static body stands where its entity does, its parent moved or itself; a moving one is moved by hand when its
    // entity no longer stands where the physics put it.
    private static bool WasMovedByHand(PhysicsBodyLink link, BodyLayout layout)
    {
        if (link.Kind == BodyKind.Static)
            return layout.Position != link.Made.Position || layout.Rotation != link.Made.Rotation;

        var transform = link.Entity.Transform;
        return transform.Position != link.WrittenPosition || transform.Rotation != link.WrittenRotation;
    }

    // The body given layout's kind, settings and - when it changed - shape, asked of the simulation in an order
    // it can take: a kind that holds no mesh before the mesh; a kind that weighs after the shape and the weight it is
    // weighed by - only a dynamic body is sent a weight, which may be half typed while the body is not. Moved, it is
    // put where its entity stands, or at putAt.
    private void ChangeBody(PhysicsBodyLink link, BodyLayout before, BodyLayout layout, bool changesShape,
        bool changesSettings, bool moves, Pose? putAt = null)
    {
        link.Made = layout;
        var id = link.Id;
        // A kind changed changes the settings compared too.
        var changesKind = before.Kind != layout.Kind;
        if (changesKind && layout.Kind != BodyKind.Dynamic)
            _simulation.SetKind(id, layout.Kind);

        if (changesShape)
            _simulation.SetParts(id, layout.Parts);

        if (changesSettings)
        {
            _simulation.SetMaterial(id, layout.Material);
            _simulation.SetLayer(id, layout.Layer);
            if (layout.Kind == BodyKind.Dynamic)
                _simulation.SetMass(id, layout.Mass, layout.Density, layout.CenterOfMass);

            _simulation.SetDamping(id, layout.LinearDamping, layout.AngularDamping);
            _simulation.SetGravityScale(id, layout.GravityScale);
            _simulation.SetCanSleep(id, layout.CanSleep);
        }

        if (changesKind && layout.Kind == BodyKind.Dynamic)
            _simulation.SetKind(id, layout.Kind);

        if (!moves)
            return;

        var transform = link.Entity.Transform;
        link.WrittenPosition = transform.Position;
        link.WrittenRotation = transform.Rotation;
        _simulation.SetPose(id, link.Frame?.Frame ?? ReferenceFrame.World,
            putAt ?? new Pose(layout.Position, layout.Rotation));
        // As the simulation draws it, so the next frame finds it standing there.
        link.PlacedPose = _simulation.InterpolatedPoseInFrameOf(id);
    }

    // Makes a body of body under a key of its own; one the physics cannot make is left until it changes.
    private void MakeBody(RigidBody body)
    {
        var parts = new BodyParts { SeenInLook = _lookNumber };
        var entity = body.Owner;
        var frame = FindFrameFor(entity, body.Kind);
        var layout = LayOut(body, parts, frame, out var parentWorld);
        if (layout == null)
        {
            _carriedShapes.GiveBack(parts.CarriedShapes);
            _refused[entity] = parts;
            return;
        }

        var key = TakeKey();
        var link = new PhysicsBodyLink(body, parts, layout, key, CountDepth(entity))
        {
            Frame = frame, ParentWorld = parentWorld
        };
        link.Id = _simulation.AddBody(new BodySettings
        {
            Frame = frame?.Frame ?? ReferenceFrame.World,
            Kind = layout.Kind,
            Parts = layout.Parts,
            Position = layout.Position,
            Rotation = layout.Rotation,
            Mass = layout.Mass,
            Density = layout.Density,
            CenterOfMass = layout.CenterOfMass,
            Material = layout.Material,
            Layer = layout.Layer,
            LinearDamping = layout.LinearDamping,
            AngularDamping = layout.AngularDamping,
            GravityScale = layout.GravityScale,
            CanSleep = layout.CanSleep,
            Data = entity
        });
        // As the simulation draws it, its turn of length one; a static body is not stood.
        if (link.Kind != BodyKind.Static)
            link.PlacedPose = _simulation.InterpolatedPoseInFrameOf(link.Id);

        _keys[entity] = key;
        _links[key] = link;
        if (link.Kind != BodyKind.Static)
            _movers.Add(link);
    }

    private void Forget(PhysicsBodyLink link)
    {
        Retire(link);
        if (_simulation.StatusOf(link.Id) != PhysicsStatus.Removed)
            _simulation.RemoveBody(link.Id);

        _links[link.Key] = null;
        _keys.Remove(link.Entity);
        _freeKeys.Add(link.Key);
        _toldOfRefusal.Remove(link.Key);
    }

    // The link is passed over from now on, its hull and mesh shapes given back.
    private void Retire(PhysicsBodyLink link)
    {
        link.IsGone = true;
        _carriedShapes.GiveBack(link.Parts.CarriedShapes);
        if (link.Kind != BodyKind.Static)
            _movers.Remove(link);
    }

    private int TakeKey()
    {
        if (_freeKeys.Count > 0)
        {
            var free = _freeKeys[^1];
            _freeKeys.RemoveAt(_freeKeys.Count - 1);
            return free;
        }

        _links.Add(null);
        return _links.Count - 1;
    }

    // The body that body and its colliders ask for in frame, its entities put in parts; null - logged - for one the
    // physics cannot make.
    private BodyLayout LayOut(RigidBody body, BodyParts parts, PhysicsFrameLink frame,
        out Matrix4x4<double> parentWorld)
    {
        var entity = body.Owner;
        parts.Add(entity);
        if (!CanStand(entity, body.Kind, frame, out parentWorld, out var world)
            || !TurnAndScaleOf(world).Decompose(out var scale, out var rotation, out _))
        {
            Log.Logger.Warning("{Entity} or its parent is flattened, mirrored, skewed or stretched unevenly; "
                               + "the physics leaves it", entity.Name);
            parts.WaitsToStand = true;
            return null;
        }

        parts.Scale = scale;
        // A static body stands where its parents put it: one of them moved, it is moved too.
        if (body.Kind == BodyKind.Static)
        {
            for (var owner = entity.Owner; owner != null; owner = owner.Owner)
            {
                parts.AddAncestor(owner);
            }
        }

        var translation = world.TranslationVector;
        if (!LayOutParts(entity, body.Kind, frame, translation, rotation, scale, parts))
        {
            Log.Logger.Warning("{Entity} has a rigid body but no collider on it or below it; the physics leaves it",
                entity.Name);
            return null;
        }

        return new BodyLayout
        {
            Kind = body.Kind,
            Parts = parts.ShapeParts,
            Position = new WorldPosition(translation),
            Rotation = rotation,
            Mass = body.Mass,
            Density = body.Density,
            CenterOfMass = body.HasCenterOfMass ? body.CenterOfMass * scale.As<float>() : null,
            Material = FindMaterial(body.MaterialPath, entity) ?? PhysicsMaterial.Default,
            Layer = FindLayer(body.Layer, entity) ?? _simulation.Layers.Default,
            LinearDamping = body.LinearDamping,
            AngularDamping = body.AngularDamping,
            GravityScale = body.GravityScale,
            CanSleep = body.CanSleep
        };
    }

    /// <summary>Lays out in <paramref name="parts"/> a part for each collider on <paramref name="entity"/> and on the
    /// entities below it that have no rigid body of their own, around the body's origin at <paramref name="origin"/>
    /// turned by <paramref name="rotation"/>, the entity scaled by <paramref name="scale"/>, for a body of
    /// <paramref name="kind"/>; false when there are none. The entities below it it looks at, and the hull and mesh
    /// shapes it takes, go in <paramref name="parts"/> too.</summary>
    private bool LayOutParts(Entity entity, BodyKind kind, PhysicsFrameLink frame, Vector3<double> origin,
        QuaternionF rotation, Vector3F scale, BodyParts parts)
    {
        _shapeParts.Clear();
        var unturn = QuaternionF.Conjugate(rotation);
        entity.VisitInDepth(current =>
        {
            if (current == entity)
            {
                AddColliders(entity, kind, current, frame, origin, unturn, scale, parts.CarriedShapes);
                return true;
            }

            // One with a body of its own is that body's: its body taken off marks this one stale (MarkOwnerStale). A
            // disabled one has no body the physics follows, so it is watched here.
            if (current.ContainsComponent<RigidBody>())
            {
                if (!current.IsEnabled)
                    parts.Add(current);

                return false;
            }

            // One disabled gives nothing now, but would once enabled.
            parts.Add(current);
            if (!current.IsEnabled)
                return false;

            AddColliders(entity, kind, current, frame, origin, unturn, scale, parts.CarriedShapes);
            return true;
        });

        if (_shapeParts.Count == 0)
            return false;

        parts.ShapeParts = [.. _shapeParts];
        return true;
    }

    private void AddColliders(Entity body, BodyKind kind, Entity entity, PhysicsFrameLink frame, Vector3<double> origin,
        QuaternionF unturn, Vector3F bodyScale, List<CarriedShapeKey> carriedShapesTaken)
    {
        // The body's own colliders stand on it exactly, as their offsets say.
        var placed = entity == body;
        var scale = bodyScale;
        var turn = QuaternionF.Identity;
        // Where the entity stands from the body's origin, taken in double: both may be far out together.
        var fromBody = Vector3F.Zero;
        // An entity turned under an uneven scale is skewed: its colliders are carried into the body by its whole matrix.
        var isSkewed = false;
        var carry = Matrix4x4F.Identity;
        foreach (var component in entity.Components)
        {
            if (component is not Collider { IsEnabled: true } collider)
                continue;

            // A mesh or ground holds no volume to weigh: a body moved by forces cannot hold one.
            if (collider is MeshCollider or HeightFieldCollider && kind == BodyKind.Dynamic)
            {
                if (_toldOfDynamicMesh.Add(entity.Uid))
                    Log.Logger.Warning("A mesh or height field collider is for a static or kinematic body; the dynamic "
                                       + "body of {Body} leaves the one of {Entity}", body.Name, entity.Name);

                continue;
            }

            if (!placed)
            {
                var placedWorld = StandInFrame(entity, frame, kind == BodyKind.Static);
                var world = TurnAndScaleOf(placedWorld);
                isSkewed = world.Determinant() != 0 && IsSkewed(world);
                if (!isSkewed && (world.Determinant() == 0 || !world.Decompose(out scale, out turn, out _)))
                {
                    Log.Logger.Warning("{Entity} is flattened; the body of {Body} leaves its colliders", entity.Name,
                        body.Name);
                    return;
                }

                if (isSkewed)
                    carry = CarryIntoBody(body, entity, bodyScale);

                fromBody = (placedWorld.TranslationVector - origin).As<float>();
                placed = true;
            }

            if (isSkewed)
            {
                var position = Vector3F.Transform(fromBody, unturn);
                AddSkewedPartCollider(body, entity, collider, carry, position, carriedShapesTaken);
                continue;
            }

            ColliderShape shape;
            try
            {
                if (!ColliderShape.TryCreate(collider, scale, _carriedShapes, carriedShapesTaken, out shape))
                {
                    Log.Logger.Warning("The physics has no shape for the {Collider} of {Entity} yet; the body of {Body} "
                                       + "leaves it", collider.GetType().Name, entity.Name, body.Name);
                    continue;
                }
            }
            catch (ArgumentException exception)
            {
                Log.Logger.Warning(exception, "The body of {Body} leaves the collider of {Entity}", body.Name, entity.Name);
                continue;
            }

            if (entity == body)
            {
                _shapeParts.Add(MakePart(collider, shape.Shape, new LocalPose(shape.Offset, shape.Turn)));
                continue;
            }

            var center = fromBody + Vector3F.Transform(shape.Offset, turn);
            _shapeParts.Add(MakePart(collider, shape.Shape,
                new LocalPose(Vector3F.Transform(center, unturn), unturn * turn * shape.Turn)));
        }
    }

    private BodyPart MakePart(Collider collider, CollisionShape shape, in LocalPose pose) => new()
    {
        Shape = shape,
        Pose = pose,
        Material = FindMaterial(collider.MaterialPath, collider.Owner),
        Layer = FindLayer(collider.Layer, collider.Owner),
        IsTrigger = collider.IsTrigger,
        Data = collider
    };

    private PhysicsMaterial? FindMaterial(string path, Entity entity)
    {
        if (string.IsNullOrEmpty(path))
            return null;

        if (_materials.TryGetValue(path, out var known))
            return known;

        PhysicsMaterial? material = null;
        if (_assets == null)
        {
            Log.Logger.Warning("The game has no assets to read the physics material {Material} of {Entity} from; it "
                               + "takes its body's or the default", path, entity?.Name);
        }
        else
        {
            try
            {
                material = _assets.Load<PhysicsMaterial>(path);
            }
            catch (Exception exception) when (exception is AssetNotFoundException or InvalidDataException or IOException
                                                  or UnauthorizedAccessException or NotSupportedException
                                                  or InvalidOperationException or ArgumentException)
            {
                Log.Logger.Warning(exception, "The physics material {Material} of {Entity} cannot be read; it takes its "
                                              + "body's or the default", path, entity?.Name);
            }
        }

        _materials[path] = material;
        return material;
    }

    private Layer? FindLayer(string name, Entity entity)
    {
        if (string.IsNullOrEmpty(name))
            return null;

        if (_simulation.Layers.TryFind(name, out var layer))
            return layer;

        if (_toldOfLayers.Add(name))
            Log.Logger.Warning("The project's physics has no layer named \"{Layer}\", which {Entity} is on; it takes its "
                               + "body's or the default", name, entity?.Name);

        return null;
    }

    // A skewed entity's collider as the hull its corners make, carried into the body and standing at position there; a
    // round one has no hull that fits it - a ball skewed is an egg - and is left out, said once.
    private void AddSkewedPartCollider(Entity body, Entity entity, Collider collider, in Matrix4x4F carry,
        Vector3F position, List<CarriedShapeKey> carriedShapesTaken)
    {
        try
        {
            if (!ColliderShape.TryCreateSkewed(collider, carry, _carriedShapes, carriedShapesTaken, out var shape))
            {
                if (_toldOfSkewedRound.Add(entity.Uid))
                    Log.Logger.Warning("{Entity} is skewed, and its {Collider} is round; the body of {Body} leaves it",
                        entity.Name, collider.GetType().Name, body.Name);

                return;
            }

            _shapeParts.Add(MakePart(collider, shape, new LocalPose(position)));
        }
        catch (ArgumentException exception)
        {
            Log.Logger.Warning(exception, "The body of {Body} leaves the collider of {Entity}", body.Name, entity.Name);
        }
    }

    // How the part's own axes stand in the body's, its place left out: the turns and scales between them, then the
    // body's scale. The body's own turn and its parents' are the body's frame, so they do not enter: no rounding of a
    // body turned in the world reaches the shape, and the shape stays the same while the body moves.
    private static Matrix4x4F CarryIntoBody(Entity body, Entity part, Vector3F bodyScale)
    {
        var carry = Matrix4x4F.Identity;
        for (var at = part; at != body && at != null; at = at.Owner)
        {
            var local = at.Transform.GetLocalMatrixF();
            local.TranslationVector = Vector3F.Zero;
            carry *= local;
        }

        return carry * Matrix4x4.CreateScale<float>(bodyScale);
    }

    // Each entity of a body that moves stood where the simulation draws its body now, once it moved or its parent did;
    // parents before their children.
    private void MoveEntities()
    {
        _placing.Clear();
        foreach (var link in _movers)
        {
            if (!link.IsGone)
                _placing.Add(link);
        }

        _placing.Sort(CompareDepths);
        foreach (var link in _placing)
        {
            var pose = _simulation.InterpolatedPoseInFrameOf(link.Id);
            var parent = link.Entity.Owner;
            var parentWorld = StandInFrame(parent, link.Frame, true);
            var stands = pose.Position == link.PlacedPose.Position && pose.Rotation == link.PlacedPose.Rotation;
            if (stands && parentWorld == link.ParentWorld && !link.MustPlace)
                continue;

            link.MustPlace = false;
            link.ParentWorld = parentWorld;
            if (parent != null && !IsTurnAndEvenScale(parentWorld))
            {
                if (!link.WarnedOfParent)
                    Log.Logger.Warning("The parent of {Entity} got stretched or mirrored; it is not stood until it is not",
                        link.Entity.Name);

                link.WarnedOfParent = true;
                continue;
            }

            link.WarnedOfParent = false;
            link.PlacedPose = pose;
            PlaceEntity(link, parent != null || link.Frame != null, parentWorld, pose);
        }

        foreach (var frame in _frames)
        {
            frame.FromWorldAsPlaced = frame.FromWorld;
        }
    }

    private void PlaceEntity(PhysicsBodyLink link, bool hasParent, in Matrix4x4<double> parentWorld, in Pose pose)
    {
        var transform = link.Entity.Transform;
        // Changed by another since the last look: left for the next one to see, not taken as the physics' own.
        var isAsRead = link.Parts.IsBodyAsRead();
        if (!hasParent)
        {
            transform.SetPose(pose.Position, pose.Rotation.As<double>(), transform.BaseScale);
        }
        else
        {
            var parentTurn = parentWorld;
            parentTurn.TranslationVector = Vector3<double>.Zero;
            if (!parentTurn.Decompose(out _, out var parentRotation, out _))
                return;

            // Into the parent's axes in double: both may stand far out, the way between them small.
            var local = new WorldPosition(Vector3<double>.TransformCoordinate(pose.Position.ToVector(),
                Matrix4x4<double>.Invert(parentWorld)));
            transform.SetPose(local, Quaternion<double>.Conjugate(parentRotation) * pose.Rotation.As<double>(),
                transform.BaseScale);
        }

        // The physics' own change, not one to make the body anew for.
        link.WrittenPosition = transform.Position;
        link.WrittenRotation = transform.Rotation;
        if (isAsRead)
            link.Parts.RereadBody();
    }

    private int FindKey(Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (!TryFindKey(entity, out var key))
            throw new ArgumentException($"The physics does not move {entity.Name}.", nameof(entity));

        return key;
    }

    // The entity's key; a rigid body given this frame, before the next look, is made now, so the game can push it at
    // once.
    private bool TryFindKey(Entity entity, out int key)
    {
        // One the simulation would not take is left now, not pushed in vain.
        if (_keys.TryGetValue(entity, out key) && StaysInSimulation(_links[key]))
            return true;

        if (_simulation == null || entity.Scene != Scene || entity.GetComponent<RigidBody>() is not { } body
            || !IsEnabledUpTheTree(entity))
            return false;

        if (_refused.TryGetValue(entity, out var refused))
        {
            // Tried again as the next look would.
            if (!refused.HaveChanged() && !(refused.WaitsToStand && CanStand(entity, body.Kind, null, out _, out _)))
                return false;

            _refused.Remove(entity);
        }

        MakeBody(body);
        if (!_keys.TryGetValue(entity, out key))
            return false;

        // Its colliders were the body above it's: that one is made without them now, before the next step.
        for (var owner = entity.Owner; owner != null; owner = owner.Owner)
        {
            if (_keys.TryGetValue(owner, out var ownerKey))
            {
                if (owner.GetComponent<RigidBody>() is { } ownerBody && StaysInSimulation(_links[ownerKey]))
                    Refresh(_links[ownerKey], ownerBody);

                break;
            }

            // A body above it the physics could not make holds nothing to take out.
            if (_refused.ContainsKey(owner))
                break;
        }

        return true;
    }

    private static bool IsEnabledUpTheTree(Entity entity)
    {
        for (var current = entity; current != null; current = current.Owner)
        {
            if (!current.IsEnabled)
                return false;
        }

        return true;
    }

    private BodyId FindBodyOfKind(Entity entity, BodyKind kind, string action)
    {
        var key = FindKey(entity);
        if (_links[key].Kind != kind)
            throw new InvalidOperationException(
                $"Only a {kind.ToString().ToLowerInvariant()} body is {action}; {entity.Name} is {_links[key].Kind}.");

        return _links[key].Id;
    }

    // Whether the physics can stand entity: a body that moves needs a turn and an even scale above it and no mirror,
    // and none may be flattened or skewed.
    private static bool CanStand(Entity entity, BodyKind kind, PhysicsFrameLink frame,
        out Matrix4x4<double> parentWorld, out Matrix4x4<double> world)
    {
        parentWorld = StandInFrame(entity.Owner, frame, kind == BodyKind.Static);
        world = StandInFrame(entity, frame, kind == BodyKind.Static);
        var turnAndScale = TurnAndScaleOf(world);
        if (kind != BodyKind.Static && (turnAndScale.Determinant() <= 0 || !IsTurnAndEvenScale(parentWorld)))
            return false;

        return turnAndScale.Determinant() != 0 && !IsSkewed(turnAndScale);
    }

    // A world's turn and scale in float, its place left out: what the checks of its shape look at.
    private static Matrix4x4F TurnAndScaleOf(in Matrix4x4<double> world)
    {
        var turnAndScale = world;
        turnAndScale.TranslationVector = Vector3<double>.Zero;
        return turnAndScale.As<float>();
    }

    private static bool IsSkewed(in Matrix4x4F world) => Matrix4x4.IsSkewed(world);

    private static bool IsTurnAndEvenScale(in Matrix4x4<double> placedWorld)
    {
        var world = TurnAndScaleOf(placedWorld);
        if (world.Determinant() <= 0 || IsSkewed(world))
            return false;

        var lengthX = Vector3F.TransformNormal(Vector3F.UnitX, world).Length();
        var lengthY = Vector3F.TransformNormal(Vector3F.UnitY, world).Length();
        var lengthZ = Vector3F.TransformNormal(Vector3F.UnitZ, world).Length();
        return MathF.Abs(lengthX - lengthY) <= 1e-4f * lengthX && MathF.Abs(lengthX - lengthZ) <= 1e-4f * lengthX;
    }

    private static int CountDepth(Entity entity)
    {
        var depth = 0;
        for (var owner = entity.Owner; owner != null; owner = owner.Owner)
        {
            depth++;
        }

        return depth;
    }

    private static int CompareDepths(PhysicsBodyLink first, PhysicsBodyLink second) => first.Depth.CompareTo(second.Depth);
}
