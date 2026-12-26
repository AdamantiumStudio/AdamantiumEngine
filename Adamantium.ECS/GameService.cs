using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using Adamantium.ECS.Components;
using Serilog;

namespace Adamantium.ECS;

/// <summary>A ready base for an <see cref="IGameService"/>: a service of the world that acts on the game's components
/// while the game plays a scene. It sleeps (<see cref="EntityService.IsActive"/> false) until a game plays
/// (<see cref="GameRun"/>), and sleeps again on pause - unless it <see cref="UpdatesWhilePaused"/> - and when the game
/// stops. Its work on the scene's components is done by processors attached to it (<see cref="IGameProcessor"/>), told
/// of the game as it is and run in its frames. A kind needs a public constructor taking the world.</summary>
public abstract class GameService : EntityService, IGameService
{
    private readonly List<IGameProcessor> _startedProcessors = [];

    protected GameService(EntityWorld world) : base(world)
    {
        IsActive = false;
    }

    public Scene Scene { get; private set; }

    /// <summary>Where the service is in the game it plays: what a processor stopped asks to know whether the game goes on
    /// without it, or ends.</summary>
    public GameServiceState State { get; private set; }

    public sealed override bool IsUpdateService => true;

    public sealed override bool IsRenderingService => false;

    public sealed override EntityServiceType ServiceType => EntityServiceType.Update;

    /// <summary>The game's code failing does not stop the frame: the service sleeps for the rest of the game.</summary>
    public sealed override bool SleepsWhenUpdateFails => true;

    /// <inheritdoc/>
    public virtual bool UpdatesWhilePaused => false;

    /// <summary>Begins the service's state (<see cref="OnStart"/>), starts its game processors in their order, then sets
    /// going what runs on what they made (<see cref="OnStarted"/>). A processor failing to start, or that last step
    /// failing, ends the start: the processors started are stopped and the service's state let go (<see cref="OnStop"/>)
    /// before the throw goes on.</summary>
    public void Start(Scene scene)
    {
        Scene = scene;
        State = GameServiceState.Starting;
        try
        {
            OnStart();
        }
        catch
        {
            State = GameServiceState.Stopped;
            throw;
        }

        try
        {
            foreach (var processor in Processors.ToArray())
            {
                if (processor is not IGameProcessor game)
                    continue;

                game.Start(scene);
                _startedProcessors.Add(game);
            }

            OnStarted();
        }
        catch
        {
            State = GameServiceState.Stopping;
            try
            {
                StopProcessors();
                OnStop();
            }
            finally
            {
                State = GameServiceState.Stopped;
            }

            throw;
        }

        State = GameServiceState.Playing;
    }

    /// <summary>Stops the game processors that started, last first - one that throws said in the log and the others
    /// stopped all the same -, then lets the service's state go (<see cref="OnStop"/>).</summary>
    public void Stop()
    {
        State = GameServiceState.Stopping;
        try
        {
            StopProcessors();
        }
        finally
        {
            try
            {
                OnStop();
            }
            finally
            {
                Scene = null;
                State = GameServiceState.Stopped;
            }
        }
    }

    /// <summary>One attached while a game plays starts at once on its scene - and is paused, the game paused. One
    /// failing to start or to pause is stopped and not attached.</summary>
    protected sealed override void OnProcessorAttached(IEntityProcessor processor)
    {
        if (State is not (GameServiceState.Playing or GameServiceState.Paused) || processor is not IGameProcessor game)
            return;

        game.Start(Scene);
        _startedProcessors.Add(game);
        if (State == GameServiceState.Paused)
            game.Pause();
    }

    /// <summary>One detached while a game plays is stopped: the game goes on without what it did.</summary>
    protected sealed override void OnProcessorDetached(IEntityProcessor processor)
    {
        if (processor is IGameProcessor game && _startedProcessors.Remove(game))
            game.Stop();
    }

    // Each taken off the list before it is stopped: one detached as another stops is stopped once, by its detaching.
    private void StopProcessors()
    {
        while (_startedProcessors.Count > 0)
        {
            var processor = _startedProcessors[^1];
            _startedProcessors.RemoveAt(_startedProcessors.Count - 1);
            try
            {
                processor.Stop();
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "The game processor {Processor} failed to stop", processor.GetType().FullName);
            }
        }
    }

    public void ComponentEdited(GameComponent component)
    {
        OnComponentEdited(component);
        foreach (var processor in _startedProcessors.ToArray())
        {
            if (_startedProcessors.Contains(processor))
                processor.ComponentEdited(component);
        }
    }

    /// <summary>Tells the game processors, then the service (<see cref="OnPause"/>): each told though one before threw,
    /// the first throw raised after.</summary>
    public void Pause()
    {
        if (State == GameServiceState.Playing)
            State = GameServiceState.Paused;

        var failure = TellProcessors(static processor => processor.Pause());
        OnPause();
        failure?.Throw();
    }

    /// <summary>Tells the service (<see cref="OnResume"/>), then the game processors: each told though one before threw,
    /// the first throw raised after.</summary>
    public void Resume()
    {
        if (State == GameServiceState.Paused)
            State = GameServiceState.Playing;

        OnResume();
        TellProcessors(static processor => processor.Resume())?.Throw();
    }

    // Each started processor told - one detached by another as it is told is told no more -, the first throw returned.
    private ExceptionDispatchInfo TellProcessors(Action<IGameProcessor> tell)
    {
        ExceptionDispatchInfo failure = null;
        foreach (var processor in _startedProcessors.ToArray())
        {
            if (!_startedProcessors.Contains(processor))
                continue;

            try
            {
                tell(processor);
            }
            catch (Exception exception)
            {
                failure ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        return failure;
    }

    /// <summary>Called when the game is paused, before the service is put to sleep: the place to hold what runs of it
    /// on its own - a thread of its own, say.</summary>
    protected virtual void OnPause()
    {
    }

    /// <summary>Called when the game goes on, before the service is woken.</summary>
    protected virtual void OnResume()
    {
    }

    /// <summary>Called when a component of the scene played was changed by the editor, awake or paused: the place to
    /// bring up to date what the service makes of it.</summary>
    protected virtual void OnComponentEdited(GameComponent component)
    {
    }

    /// <summary>Called once when a game starts, its <see cref="Scene"/> given, before its first frame: the place to begin
    /// the service's state anew.</summary>
    protected virtual void OnStart()
    {
    }

    /// <summary>Called once when a game starts, after its game processors started: the place to set going what runs on
    /// what they made - a thread of its own, say.</summary>
    protected virtual void OnStarted()
    {
    }

    /// <summary>Called once when the game stops, after its game processors stopped, before the scene is let go.</summary>
    protected virtual void OnStop()
    {
    }

    /// <summary>Every component of type <typeparamref name="T"/> in the scene played, on entities enabled in their tree:
    /// a selection from the scene's index (<see cref="Scene.Components"/>), nothing allocated. Empty while no game plays.
    /// </summary>
    protected ComponentSelection<T> Each<T>() where T : class, IComponent => Scene?.Components.Of<T>() ?? default;

    /// <summary>The components of <paramref name="query"/> in the scene played: of its type, on entities enabled in their
    /// tree that meet its conditions. Make the query once and keep it; empty while no game plays.</summary>
    protected ComponentSelection<T> Each<T>(ComponentQuery<T> query) where T : class, IComponent =>
        Scene?.Components.Select(query) ?? default;
}
