namespace Adamantium.Pulsar;

/// <summary>Decodes a sound's packets one by one, in the order a container hands them over, on one thread at a time.
/// </summary>
public interface ISoundPacketDecoder : IDisposable
{
    AudioFormat Format { get; }

    /// <summary>The most frames one packet decodes to: the room <see cref="Decode"/> is to be given.</summary>
    int MostFramesPerPacket { get; }

    /// <summary>Decodes <paramref name="packet"/> into <paramref name="samples"/>, whole frames with the channels side by
    /// side, and returns how many frames it gave: none for a packet that is not sound, or for the first after the
    /// beginning or <see cref="Reset"/> of a codec whose blocks overlap the next. A damaged packet gives silence as long
    /// as it says it is, or none where it does not say.</summary>
    /// <exception cref="ArgumentException"><paramref name="samples"/> has room for fewer than
    /// <see cref="MostFramesPerPacket"/> frames.</exception>
    int Decode(ReadOnlySpan<byte> packet, Span<float> samples);

    /// <summary>How many packets late a packet's frames come: <see cref="Decode"/> gives those of the packet this many
    /// before the one it is given, and <see cref="Finish"/> those of the last packets.</summary>
    int PacketsHeld => 0;

    /// <summary>Gives the frames still held once the packets are over, as <see cref="Decode"/> gives them - at most
    /// <see cref="MostFramesPerPacket"/> at a time - and returns how many; none once all are given.</summary>
    /// <exception cref="ArgumentException"><paramref name="samples"/> has room for fewer than
    /// <see cref="MostFramesPerPacket"/> frames.</exception>
    int Finish(Span<float> samples) => 0;

    /// <summary>The next packet decoded does not follow the last one, as after a seek.</summary>
    void Reset();
}
