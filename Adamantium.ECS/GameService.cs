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

    public sealed override bool IsUpdateService => true;

    public sealed override bool IsRenderingService => false;

    public sealed override EntityServiceType ServiceType => EntityServiceType.Update;

    /// <summary>The game's code failing does not stop the frame: the service sleeps for the rest of the game.</summary>
    public sealed override bool SleepsWhenUpdateFails => true;

    /// <inheritdoc/>
    public virtual bool UpdatesWhilePaused => false;

    /// <summary>Begins the service's state (<see cref="OnStart"/>), starts its game processors in their order, then sets
    /// going what runs on what they made (<see cref="OnStarted"/>). A processor failing to start ends the start: those
    /// started before it are stopped and the service's state let go (<see cref="OnStop"/>) before the throw goes on.
    /// </summary>
    public void Start(Scene scene)
    {
        Scene = scene;
        OnStart();
        try
        {
            foreach (var processor in Processors.ToArray())
            {
                if (processor is not IGameProcessor game)
                    continue;

                game.Start(scene);
                _startedProcessors.Add(game);
            }
        }
        catch
        {
            StopProcessors();
            OnStop();
            throw;
        }

        OnStarted();
    }

    /// <summary>Stops the game processors that started and are attached still, last first - one that throws said in the
    /// log and the others stopped all the same -, then lets the service's state go (<see cref="OnStop"/>).</summary>
    public void Stop()
    {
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
            }
        }
    }

    private void StopProcessors()
    {
        try
        {
            for (var i = _startedProcessors.Count - 1; i >= 0; i--)
            {
                if (!IsAttached(_startedProcessors[i]))
                    continue;

                try
                {
                    _startedProcessors[i].Stop();
                }
                catch (Exception exception)
                {
                    Log.Logger.Error(exception, "The game processor {Processor} failed to stop",
                        _startedProcessors[i].GetType().FullName);
                }
            }
        }
        finally
        {
            _startedProcessors.Clear();
        }
    }

    public void ComponentEdited(GameComponent component)
    {
        OnComponentEdited(component);
        foreach (var processor in _startedProcessors)
        {
            if (IsAttached(processor))
                processor.ComponentEdited(component);
        }
    }

    /// <summary>Tells the game processors, then the service (<see cref="OnPause"/>): each told though one before threw,
    /// the first throw raised after.</summary>
    public void Pause()
    {
        ExceptionDispatchInfo failure = null;
        foreach (var processor in _startedProcessors)
        {
            if (!IsAttached(processor))
                continue;

            try
            {
                processor.Pause();
            }
            catch (Exception exception)
            {
                failure ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        OnPause();
        failure?.Throw();
    }

    /// <summary>Tells the service (<see cref="OnResume"/>), then the game processors: each told though one before threw,
    /// the first throw raised after.</summary>
    public void Resume()
    {
        OnResume();
        ExceptionDispatchInfo failure = null;
        foreach (var processor in _startedProcessors)
        {
            if (!IsAttached(processor))
                continue;

            try
            {
                processor.Resume();
            }
            catch (Exception exception)
            {
                failure ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        failure?.Throw();
    }

    // One detached while the game plays ends its part itself, as it is detached; it is told no more.
    private bool IsAttached(IGameProcessor processor) => Processors.Contains(processor);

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
