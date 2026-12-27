using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.DarkMatter;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.ECS.Physics;

/// <summary>The physics of a game, the system: owns the game's <see cref="PhysicsSimulation"/>, stepping on a thread of
/// its own while the game plays, answers the game's code (<see cref="IPhysicsService"/>), and runs its processors - the
/// <see cref="PhysicsProcessor"/> attached to it, which lays the scene out in the simulation and stands the entities
/// around the steps, then the others, which read what the frame left. With no physics processor nothing moves.</summary>
public sealed partial class PhysicsService : GameService, IPhysicsService
{
    /// <summary>The service's <see cref="EntityService.Priority"/>: before the others, so the entities it stands are
    /// placed by the transforms in the same frame.</summary>
    public const int UpdatePriority = -1;

    private readonly bool _stepsOnOwnThread;
    private readonly List<EntityContactEventArgs> _contacts = [];

    private PhysicsSettings _settings = new();
    private Vector3F _gravity = new(0, 9.81f, 0);
    private PhysicsSettings _settingsBeforeGame;
    private Vector3F _gravityBeforeGame;
    private PhysicsSimulation _simulation;
    private ProjectPhysics _project;

    public PhysicsService(EntityWorld world) : this(world, true)
    {
    }

    /// <summary>A service stepping on the world's thread, in its frames, when <paramref name="stepsOnOwnThread"/> is
    /// false: for tests that step by hand.</summary>
    internal PhysicsService(EntityWorld world, bool stepsOnOwnThread) : base(world)
    {
        _stepsOnOwnThread = stepsOnOwnThread;
        Priority = UpdatePriority;
    }

    /// <summary>The simulation of the game playing, for its physics processors; null while none plays.</summary>
    internal PhysicsSimulation Simulation => _simulation;

    /// <inheritdoc/>
    public ProjectPhysics Project
    {
        get => _project;
        set
        {
            if (_simulation != null)
                throw new InvalidOperationException("The project's physics is changed only while no game plays.");

            if (value?.FindProblem() is { } problem)
                throw new ArgumentException(problem.Message, nameof(value));

            _project = value;
        }
    }

    /// <inheritdoc/>
    public PhysicsSettings Settings
    {
        get => _settings;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _settings = value;
        }
    }

    /// <inheritdoc/>
    public Vector3F Gravity
    {
        get => _gravity;
        set
        {
            RequireFinite(value, nameof(value));
            _gravity = value;
            if (_simulation != null)
                _simulation.Gravity = value;
        }
    }

    /// <inheritdoc/>
    public StepStatistics LastStep => _simulation?.LastStep ?? default;

    /// <inheritdoc/>
    public bool Moves(Entity entity) => FindProcessor() is { } processor && processor.TryFindBody(entity, out _);

    /// <inheritdoc/>
    public Vector3F GetLinearVelocity(Entity entity) => _simulation.LinearVelocityOf(RequireProcessor(entity).FindBody(entity));

    /// <inheritdoc/>
    public Vector3F GetAngularVelocity(Entity entity) => _simulation.AngularVelocityOf(RequireProcessor(entity).FindBody(entity));

    /// <inheritdoc/>
    public float GetMass(Entity entity) => _simulation.MassOf(RequireProcessor(entity).FindBody(entity));

    /// <inheritdoc/>
    public bool IsSleeping(Entity entity) => _simulation.IsSleeping(RequireProcessor(entity).FindBody(entity));

    /// <inheritdoc/>
    public void SetLinearVelocity(Entity entity, Vector3F velocity)
    {
        RequireFinite(velocity, nameof(velocity));
        _simulation.SetLinearVelocity(RequireProcessor(entity).FindMovingBody(entity), velocity);
    }

    /// <inheritdoc/>
    public void SetAngularVelocity(Entity entity, Vector3F velocity)
    {
        RequireFinite(velocity, nameof(velocity));
        _simulation.SetAngularVelocity(RequireProcessor(entity).FindMovingBody(entity), velocity);
    }

    /// <inheritdoc/>
    public void SetForce(Entity entity, Vector3F force)
    {
        RequireFinite(force, nameof(force));
        _simulation.SetForce(RequireProcessor(entity).FindDynamicBody(entity), force);
    }

    /// <inheritdoc/>
    public void SetTorque(Entity entity, Vector3F torque)
    {
        RequireFinite(torque, nameof(torque));
        _simulation.SetTorque(RequireProcessor(entity).FindDynamicBody(entity), torque);
    }

    /// <inheritdoc/>
    public void ApplyImpulse(Entity entity, Vector3F impulse)
    {
        RequireFinite(impulse, nameof(impulse));
        _simulation.ApplyImpulse(RequireProcessor(entity).FindDynamicBody(entity), impulse);
    }

    /// <inheritdoc/>
    public void ApplyImpulse(Entity entity, Vector3F impulse, WorldPosition point)
    {
        RequireFinite(impulse, nameof(impulse));
        if (!point.IsFinite)
            throw new ArgumentOutOfRangeException(nameof(point), point, "The point must be finite.");

        _simulation.ApplyImpulse(RequireProcessor(entity).FindDynamicBody(entity), impulse, point);
    }

    /// <inheritdoc/>
    public void ApplyAngularImpulse(Entity entity, Vector3F impulse)
    {
        RequireFinite(impulse, nameof(impulse));
        _simulation.ApplyAngularImpulse(RequireProcessor(entity).FindDynamicBody(entity), impulse);
    }

    /// <inheritdoc/>
    public void MoveKinematic(Entity entity, in Pose pose) =>
        _simulation.MoveKinematic(RequireProcessor(entity).FindKinematicBody(entity), pose);

    /// <inheritdoc/>
    public void WakeUp(Entity entity) => _simulation.WakeUp(RequireProcessor(entity).FindBody(entity));

    /// <inheritdoc/>
    public void WakeUp(in BoundingBox<double> area) => RequireGame().WakeUp(area);

    /// <inheritdoc/>
    public void ApplyRadialImpulse(WorldPosition center, float radius, float strength) =>
        RequireGame().ApplyRadialImpulse(center, radius, strength);

    /// <inheritdoc/>
    public bool TryFindBody(Entity entity, out BodyId body)
    {
        body = BodyId.None;
        return entity != null && FindProcessor() is { } processor && processor.TryFindBody(entity, out body);
    }

    /// <inheritdoc/>
    public bool TryFindFrame(Entity source, out ReferenceFrame frame)
    {
        frame = ReferenceFrame.World;
        return source != null && FindProcessor() is { } processor && processor.TryFindFrame(source, out frame);
    }

    /// <inheritdoc/>
    public void AddStepHook(IStepHook hook)
    {
        ArgumentNullException.ThrowIfNull(hook);
        RequireGame().AddStepHook(hook);
    }

    /// <inheritdoc/>
    public void RemoveStepHook(IStepHook hook)
    {
        ArgumentNullException.ThrowIfNull(hook);
        _simulation?.RemoveStepHook(hook);
    }

    /// <summary>Awake through a pause, though nothing steps: the cameras orbiting in the game are still told the
    /// ground, so one turned while paused keeps out of it.</summary>
    public override bool UpdatesWhilePaused => true;

    /// <summary>The frame of the game playing: the physics processor brings the bodies up to the scene, the simulation
    /// steps - unless ground is still being made under a body (<see cref="Components.IMadeGround.IsGroundReady"/>)
    /// -, the contacts are told, the physics processor stands the entities - then every processor's own frame. Paused,
    /// only the cameras are told the ground.</summary>
    public override void Update(AppTime appTime)
    {
        if (State == GameServiceState.Paused)
        {
            FindProcessor()?.TellCamerasTheGround();
            return;
        }

        if (_simulation != null)
        {
            var processor = FindProcessor();
            processor?.BeginFrame();
            Step(appTime.FrameTime, processor?.IsGroundReady ?? true);
            TellContacts();
            // Found again: a step hook or a contact's handler may have detached it, or attached another.
            FindProcessor()?.EndFrame();
        }

        base.Update(appTime);
    }

    /// <inheritdoc/>
    public void FollowGravitySources()
    {
        if (_simulation != null)
            FindProcessor()?.CarryEntities();
    }

    // Ground still being made is waited for: no time passes for the bodies meanwhile.
    private void Step(double seconds, bool isGroundReady)
    {
        if (!_stepsOnOwnThread)
        {
            _simulation.Advance(isGroundReady ? seconds : 0);
            return;
        }

        if (isGroundReady)
            _simulation.Start();
        else
            _simulation.Pause();

        _simulation.Update(seconds);
    }

    /// <summary>Stops the game's physics too when the service leaves its world while a game plays.</summary>
    public override void UnloadContent()
    {
        if (Scene != null)
            Stop();

        base.UnloadContent();
    }

    protected override void OnStart()
    {
        TakeProjectSection();
        var settings = _project?.ToSettings() ?? _settings;
        var gravity = Scene?.Environment is { HasOwnGravity: true } own ? own.Gravity : _project?.Gravity ?? _gravity;
        _simulation = new PhysicsSimulation(settings) { Gravity = gravity };
        _settingsBeforeGame = _settings;
        _gravityBeforeGame = _gravity;
        _gravity = gravity;
        try
        {
            DefineLayers();
        }
        catch
        {
            OnStop();
            throw;
        }
    }

    /// <summary>The scene laid out by the physics processors, the simulation steps on its own thread.</summary>
    protected override void OnStarted()
    {
        if (_stepsOnOwnThread)
            _simulation?.Start(followsFrames: true);
    }

    // The project's physics from the section the game was started with, when there is one; one that cannot be read is
    // said in the log and the physics stays as it was.
    private void TakeProjectSection()
    {
        if (!LaunchSections.Of(EntityWorld).TryGet(ProjectPhysics.SectionName, out var data))
            return;

        try
        {
            using var stream = new System.IO.MemoryStream(data, false);
            _project = ProjectPhysics.Read(stream);
        }
        catch (PhysicsFileException exception)
        {
            Log.Logger.Warning(exception, "The project's physics the game was started with is not read");
        }
    }

    protected override void OnStop()
    {
        EndGame();
        if (_settingsBeforeGame == null)
            return;

        _settings = _settingsBeforeGame;
        _gravity = _gravityBeforeGame;
        _settingsBeforeGame = null;
    }

    protected override void OnPause() => _simulation?.Pause();

    protected override void OnResume()
    {
        if (_stepsOnOwnThread)
            _simulation?.Start();
    }

    // The physics processors stopped before - by the game service -, the simulation let go.
    private void EndGame()
    {
        _simulation?.Dispose();
        _simulation = null;
        _contacts.Clear();
    }

    // The physics processor that lays the game playing out: one of its kind is attached at most.
    private PhysicsProcessor FindProcessor()
    {
        for (var i = 0; i < Processors.Count; i++)
        {
            if (Processors[i] is PhysicsProcessor { PlaysAGame: true } physics)
                return physics;
        }

        return null;
    }

    // The physics processor of the game playing, asked of entity: with none, the physics moves nothing.
    private PhysicsProcessor RequireProcessor(Entity entity) => FindProcessor()
        ?? throw new ArgumentException($"The physics does not move {entity?.Name}: no physics processor lays the game "
                                       + "out.", nameof(entity));

    private void DefineLayers()
    {
        if (_project == null)
            return;

        var layers = _simulation.Layers;
        foreach (var layer in _project.Layers ?? [])
        {
            if (string.IsNullOrWhiteSpace(layer?.Name) || layers.TryFind(layer.Name, out _))
            {
                Log.Logger.Warning("The project's physics names a layer \"{Layer}\" with no name or twice; it is left out",
                    layer?.Name);
                continue;
            }

            if (!layers.TryDefine(layer.Name))
            {
                Log.Logger.Warning("The project's physics names more than {Count} layers; those after are left out",
                    PhysicsLayers.Count);
                break;
            }
        }

        foreach (var pair in _project.Apart ?? [])
        {
            if (pair?.First == null || pair.Second == null || !layers.TryFind(pair.First, out var first)
                || !layers.TryFind(pair.Second, out var second))
            {
                Log.Logger.Warning("The project's physics keeps apart \"{First}\" and \"{Second}\", not both its layers; "
                                   + "they collide", pair?.First, pair?.Second);
                continue;
            }

            layers.SetCollides(first, second, false);
        }
    }

    private static void RequireFinite(Vector3F vector, string parameterName)
    {
        if (!float.IsFinite(vector.X) || !float.IsFinite(vector.Y) || !float.IsFinite(vector.Z))
            throw new ArgumentOutOfRangeException(parameterName, vector, "The vector must be finite.");
    }
}
