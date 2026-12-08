using Adamantium.ECS.Components;

namespace Adamantium.ECS;

/// <summary>A processor of a <see cref="GameService"/> that works while a game plays: attached to the service
/// (<see cref="EntityService.AttachProcessor"/>), it is told as the service is - the game starting, pausing, going on,
/// a component edited, the game stopping - and run in the service's frames between. One attached while a game plays is
/// run in its frames unstarted, and starts with the next game; one detached while a game plays ends its part itself as it
/// is detached, and is told no more.</summary>
public interface IGameProcessor : IEntityProcessor
{
    /// <summary>The game starts on <paramref name="scene"/>, after its service began its own state: the processor takes
    /// the scene and begins its state anew.</summary>
    void Start(Scene scene);

    /// <summary>The game stops, before its service lets its own state go: the processor lets the scene go. Told only of a
    /// processor whose start went through.</summary>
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
