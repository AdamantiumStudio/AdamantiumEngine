using Adamantium.Mathematics;
using Adamantium.Pulsar;

namespace Adamantium.ECS.Audio;

/// <summary>An <see cref="Components.AudioSource"/> of the scene as the <see cref="AudioService"/> plays it.</summary>
internal sealed class PlayedSource
{
    /// <summary>Whether it is to play: on start, or as the game's code asked.</summary>
    public bool Wanted;
    public VoiceId Voice;
    public SourceTaking Taken;
    public float Volume;
    public float Pitch;
    public float Occlusion;
    public VoiceSends Sends;
    public WorldPosition Position;
    public long SeenFrame;
}
