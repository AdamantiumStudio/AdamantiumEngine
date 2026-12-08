namespace Adamantium.Pulsar.Tests;

/// <summary>A decoder whose reads wait at its storage's gate.</summary>
internal sealed class GatedDecoder(ISoundDecoder decoder, GatedStorage storage) : ISoundDecoder
{
    public AudioFormat Format => decoder.Format;

    public long Frames => decoder.Frames;

    public SoundLoop? Loop => decoder.Loop;

    public int Read(Span<float> samples)
    {
        if (!storage.Gate.IsSet)
        {
            storage.Waiting.Set();
            storage.Gate.Wait();
        }

        return decoder.Read(samples);
    }

    public void Seek(long frame) => decoder.Seek(frame);

    public void Dispose() => decoder.Dispose();
}
