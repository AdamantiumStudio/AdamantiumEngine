using Adamantium.Pulsar;

namespace Adamantium.ECS.Audio;

/// <summary>The sound of a game, as its code asks for it: the <see cref="Components.AudioSource"/> of an entity played and
/// stopped, and how loud the game is. Answered while a game plays, on the world's thread.</summary>
public interface IAudioService
{
    /// <summary>The engine the game's sound is mixed in while a game plays; null while none does.</summary>
    AudioEngine Engine { get; }

    /// <summary>How loud the whole game is: 1 as it is, 0 silent, more than 1 louder; kept from one game to the next.
    /// </summary>
    /// <exception cref="System.ArgumentOutOfRangeException">Less than 0, or not finite.</exception>
    float Volume { get; set; }

    /// <summary>Plays the audio source of <paramref name="entity"/> from its beginning: again, where it plays already.
    /// </summary>
    /// <exception cref="System.InvalidOperationException">No game plays, the entity has no audio source, no audio
    /// processor plays the scene's sources, or the engine has no voice to spare.</exception>
    void Play(Entity entity);

    /// <summary>Stops the audio source of <paramref name="entity"/>, where it plays.</summary>
    void Stop(Entity entity);

    /// <summary>Whether the audio source of <paramref name="entity"/> plays: paused with the game, or waiting for its sound
    /// to be read, too.</summary>
    bool IsPlaying(Entity entity);

    /// <summary>The voice of <see cref="Engine"/> the audio source of <paramref name="entity"/> plays in; none while it
    /// does not play.</summary>
    VoiceId VoiceOf(Entity entity);
}
