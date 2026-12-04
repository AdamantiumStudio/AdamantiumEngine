namespace Adamantium.Pulsar.Tests;

/// <summary>A live storage: its sound - a ramp, each frame's sample its number - comes a part at a time, as a live
/// stream's does; what is not given yet is not read.</summary>
internal sealed class TricklingStorage : ISoundStorage
{
    private long _given;

    public static AudioFormat Format { get; } = new(48000, 1);

    public long Given => Interlocked.Read(ref _given);

    public bool IsLive => true;

    /// <summary>The next frames come.</summary>
    public void Give(long frames) => Interlocked.Add(ref _given, frames);

    public Stream Open() => Stream.Null;

    public ISoundDecoder OpenDecoder(Stream file)
    {
        file.Dispose();
        return new TricklingDecoder(this);
    }
}
