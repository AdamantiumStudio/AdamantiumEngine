namespace Adamantium.Pulsar;

/// <summary>One block of a bus's sound, as an <see cref="IBusProcessor"/> is given it: its frames side by side, left and
/// right, before the bus's volume.</summary>
public readonly ref struct AudioBlock
{
    internal AudioBlock(Span<float> samples, int channels, long frame, float startGain, float endGain)
    {
        Samples = samples;
        Channels = channels;
        Frame = frame;
        StartGain = startGain;
        EndGain = endGain;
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

    /// <summary>What the bus's samples are played at after the processor, at the frame before the block: its volume, and
    /// 0 while it is muted, waits, is being removed or is under another bus's solo. What the processor makes beyond the
    /// block - what it measures, or hands on - follows the bus by it, as loud as it is heard.</summary>
    public float StartGain { get; }

    /// <summary>As <see cref="StartGain"/>, at the block's last frame; between the two it moves evenly
    /// (<see cref="GainAt"/>).</summary>
    public float EndGain { get; }

    /// <summary>What the bus's samples are played at, at frame <paramref name="frame"/> of the block.</summary>
    public float GainAt(int frame) => StartGain + (EndGain - StartGain) * (frame + 1) / Frames;
}
