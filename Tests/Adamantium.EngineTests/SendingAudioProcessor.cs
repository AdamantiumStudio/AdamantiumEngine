using Adamantium.ECS.Audio;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Adamantium.Pulsar;

namespace Adamantium.EngineTests;

/// <summary>An audio processor that sends every source to a bus of its own too, as loud as told.</summary>
internal sealed class SendingAudioProcessor : AudioProcessor
{
    public float Volume { get; set; } = 1;

    public BusId Room { get; private set; }

    public int AskedAsItBegins { get; private set; }

    protected override VoiceSends SendsOf(AudioSource source, WorldPosition position)
    {
        if (Room == default)
            Room = Engine.AddBus(GameBus);

        if (!IsPlaying(source))
            AskedAsItBegins++;

        return new VoiceSends(new VoiceSend(Room, Volume));
    }
}
