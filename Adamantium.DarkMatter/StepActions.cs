using Adamantium.DarkMatter.Shapes;
using Adamantium.DarkMatter.Simulation;

namespace Adamantium.DarkMatter;

/// <summary>What an <see cref="IStepHook"/> reads of the bodies and does to them in the step about to be solved: their
/// state as the steps left it so far, and pushes felt in this step alone. A push reaches only a body that can take it -
/// a force, a torque or an impulse a dynamic one, a velocity one that moves - as the simulation's own actions do. A body
/// the simulation does not hold now is refused; <see cref="Contains"/> tells. All that is told of a body in a
/// <see cref="ReferenceFrame"/>, and to it, is in the frame's own axes, from the frame's origin.</summary>
public readonly ref struct StepActions
{
    private readonly SimulationStepper _stepper;

    internal StepActions(SimulationStepper stepper) => _stepper = stepper;

    /// <summary>How long the step is, in seconds.</summary>
    public float StepSeconds => _stepper.World.StepSeconds;

    public long StepNumber => _stepper.StepNumber;

    /// <summary>The pull of gravity where <paramref name="body"/>'s center of mass is, in meters per second squared.
    /// </summary>
    public Vector3F GravityOf(BodyId body) => _stepper.World.GetGravity(_stepper.FindHandle(body));

    /// <summary>Whether the simulation holds <paramref name="body"/> in this step.</summary>
    public bool Contains(BodyId body) => _stepper.HasBody(body);

    /// <summary>The frame of reference <paramref name="body"/> is in, in whose axes it is told of here.</summary>
    public ReferenceFrame FrameOf(BodyId body) => new(_stepper.World.GetFrame(_stepper.FindHandle(body)));

    public BodyKind KindOf(BodyId body) => _stepper.World.GetKind(_stepper.FindHandle(body));

    public Pose PoseOf(BodyId body) => _stepper.World.GetPose(_stepper.FindHandle(body));

    public WorldPosition CenterOfMassOf(BodyId body) => _stepper.World.GetCenterOfMass(_stepper.FindHandle(body));

    public Vector3F LinearVelocityOf(BodyId body) => _stepper.World.GetLinearVelocity(_stepper.FindHandle(body));

    public Vector3F AngularVelocityOf(BodyId body) => _stepper.World.GetAngularVelocity(_stepper.FindHandle(body));

    /// <summary>The mass of <paramref name="body"/> as the simulation weighed it, in kilograms.</summary>
    public float MassOf(BodyId body) => _stepper.World.GetMass(_stepper.FindHandle(body));

    /// <summary>Pushes the center of <paramref name="body"/> in this step alone, in newtons.</summary>
    public void ApplyForce(BodyId body, Vector3F force)
    {
        if (FindDynamic(body, out var handle))
            _stepper.World.ApplyForce(handle, force);
    }

    /// <summary>Turns <paramref name="body"/> in this step alone, in newton meters.</summary>
    public void ApplyTorque(BodyId body, Vector3F torque)
    {
        if (FindDynamic(body, out var handle))
            _stepper.World.ApplyTorque(handle, torque);
    }

    /// <summary>Strikes <paramref name="body"/> at <paramref name="point"/> of the world, in newton seconds.</summary>
    public void ApplyImpulse(BodyId body, Vector3F impulse, WorldPosition point)
    {
        if (FindDynamic(body, out var handle))
            _stepper.World.ApplyImpulse(handle, impulse, point);
    }

    /// <summary>Puts the origin of <paramref name="body"/> at <paramref name="pose"/> at once, as a jump, not a motion: it is
    /// drawn there from this step on, its velocity as it was.</summary>
    public void SetPose(BodyId body, in Pose pose)
    {
        if (FindMoving(body, out var handle))
            _stepper.SetPose(body, handle, pose);
    }

    /// <summary>Sets the velocity of <paramref name="body"/>, in force past a move to a pose asked before.</summary>
    public void SetLinearVelocity(BodyId body, Vector3F velocity)
    {
        if (FindMoving(body, out var handle))
            _stepper.SetLinearVelocity(body, handle, velocity);
    }

    /// <summary>Sets the spin of <paramref name="body"/>, in force past a move to a pose asked before.</summary>
    public void SetAngularVelocity(BodyId body, Vector3F velocity)
    {
        if (FindMoving(body, out var handle))
            _stepper.SetAngularVelocity(body, handle, velocity);
    }

    /// <summary>Where a ray from <paramref name="origin"/> along <paramref name="direction"/> first meets a body within
    /// <paramref name="maxDistance"/> meters, as the bodies stand for the step about to be solved - what a wheel looks
    /// down for. A ray starting inside a body meets it at once. It goes in the frame of reference of the body the
    /// filter passes by, or in the world.</summary>
    public bool RayCast(WorldPosition origin, Vector3F direction, float maxDistance, out RayHit hit,
        in QueryFilter filter = default)
    {
        hit = default;
        var except = ExceptOf(filter);
        if (!_stepper.World.RayCast(origin, direction, maxDistance, out var met, except, filter.Layers.Bits,
                filter.MeetsTriggers, FrameOf(except)))
            return false;

        hit = new RayHit(_stepper.IdOf(met.Body), met.Part, met.Position, met.Normal, met.Distance);
        return true;
    }

    /// <summary>The first body <paramref name="shape"/> meets moved by <paramref name="translation"/> without turning,
    /// and where it stops, as the bodies stand for the step about to be solved - a wheel swept down along its
    /// suspension. Meshes and height fields are met; they cannot be cast. It goes in the frame of reference of the body
    /// the filter passes by, or in the world.</summary>
    public bool CastShape(CollisionShape shape, in Pose pose, Vector3F translation, out ShapeHit hit,
        in QueryFilter filter = default)
    {
        hit = default;
        var except = ExceptOf(filter);
        if (!_stepper.World.CastShape(shape, pose, translation, out var met, except, filter.Layers.Bits,
                filter.MeetsTriggers, FrameOf(except)))
            return false;

        hit = new ShapeHit(_stepper.IdOf(met.Body), met.Part, met.Position, met.Normal, met.Distance);
        return true;
    }

    /// <summary>The surface of <paramref name="body"/>'s part at <paramref name="part"/> among its parts - a hit's, what
    /// a wheel stands on (<see cref="PhysicsMaterial.Surface"/>); null for none, or for a body the simulation does not
    /// hold now.</summary>
    public string SurfaceOf(BodyId body, int part) =>
        _stepper.HasBody(body) ? _stepper.World.SurfaceOf(_stepper.FindHandle(body), part) : null;

    private BodyHandle ExceptOf(in QueryFilter filter) =>
        filter.Except.IsNone || !_stepper.HasBody(filter.Except) ? default : _stepper.FindHandle(filter.Except);

    private int FrameOf(BodyHandle body) => body.IsValid ? _stepper.World.GetFrame(body) : 0;

    private bool FindDynamic(BodyId body, out BodyHandle handle)
    {
        handle = _stepper.FindHandle(body);
        return _stepper.World.GetKind(handle) == BodyKind.Dynamic;
    }

    private bool FindMoving(BodyId body, out BodyHandle handle)
    {
        handle = _stepper.FindHandle(body);
        return _stepper.World.GetKind(handle) != BodyKind.Static;
    }
}
