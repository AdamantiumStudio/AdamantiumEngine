namespace Adamantium.Pulsar;

/// <summary>One block of a bus's sound, as an <see cref="IBusProcessor"/> is given it: its frames side by side, left and
/// right, before the bus's volume.</summary>
public readonly ref struct AudioBlock
{
    internal AudioBlock(Span<float> samples, int channels, long frame)
    {
        Samples = samples;
        Channels = channels;
        Frame = frame;
    }

    /// <summary>The block's samples, changed in place: what is in them when the processor returns is what the bus plays.
    /// Silence where nothing played through the bus.</summary>
    public Span<float> Samples { get; }

    /// <summary>Samples to a frame.</summary>
    public int Channels { get; }

    /// <summary>How many frames it holds.</summary>
    public int Frames => Samples.Length / Channels;

    /// <summary>The engine's frame the block begins at: it counts from the engine's first block, at its sample rate.</summary>
    public long Frame { get; }
}
