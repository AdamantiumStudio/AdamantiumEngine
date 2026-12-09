using Adamantium.ECS.Components;

namespace Adamantium.ECS;

/// <summary>A processor of a <see cref="GameService"/> that works while a game plays: attached to the service
/// (<see cref="EntityService.AttachProcessor"/>), it is told as the service is - the game starting, pausing, going on,
/// a component edited, the game stopping - and run in the service's frames between. One attached while a game plays
/// starts at once, and is paused if the game is; one detached while a game plays is stopped.</summary>
public interface IGameProcessor : IEntityProcessor
{
    /// <summary>The game starts on <paramref name="scene"/>, after its service began its own state - or the processor is
    /// attached while it plays: the processor takes the scene and begins its state anew.</summary>
    void Start(Scene scene);

    /// <summary>The game stops, before its service lets its own state go - or the processor is detached while it plays,
    /// the service going on: the processor takes out of the service's state what it put there and lets the scene go.
    /// Told only of a processor whose start went through.</summary>
    void Stop();

    /// <summary>The game is paused, before its service holds what runs of it on its own.</summary>
    void Pause()
    {
    }

    /// <summary>The game goes on, after its service let what it held run again.</summary>
    void Resume()
    {
    }

    /// <summary>A component of the scene played was changed by the editor, after its service brought itself up to date.
    /// </summary>
    void ComponentEdited(GameComponent component)
    {
    }
}
