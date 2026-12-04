namespace Adamantium.Pulsar.Tests;

/// <summary>Reads a <see cref="TricklingStorage"/>'s sound as far as it is given: fewer frames than asked where no more
/// came yet.</summary>
internal sealed class TricklingDecoder(TricklingStorage storage) : ISoundDecoder
{
    private long _next;

    public AudioFormat Format => TricklingStorage.Format;

    public long Frames => -1;

    public SoundLoop? Loop => null;

    public int Read(Span<float> samples)
    {
        var frames = (int)Math.Min(samples.Length, Math.Max(0, storage.Given - _next));
        for (var index = 0; index < frames; index++)
        {
            samples[index] = (_next + index) % 1000 / 1000f;
        }

        _next += frames;
        return frames;
    }

    public void Seek(long frame) => _next = frame;

    public void Dispose()
    {
    }
}
