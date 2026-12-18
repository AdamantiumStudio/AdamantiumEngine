namespace Adamantium.Pulsar;

/// <summary>Writes a sound file block by block, on one thread at a time: made by <see cref="SoundFile.Create"/>.</summary>
public interface ISoundEncoder : IDisposable
{
    AudioFormat Format { get; }

    long Frames { get; }

    /// <summary>Codes <paramref name="samples"/>: whole frames, the channels of each side by side.</summary>
    /// <exception cref="ArgumentException">Not whole frames.</exception>
    /// <exception cref="InvalidOperationException">It is finished.</exception>
    void Write(ReadOnlySpan<float> samples);

    /// <summary>Writes what it holds back, and its header where the stream can seek; disposed without it, it is cut off.</summary>
    void Finish();
}
