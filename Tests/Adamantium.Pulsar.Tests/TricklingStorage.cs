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

    // Only forward, as a connection's: it has no length to ask.
    public Stream Open() => new System.IO.Compression.GZipStream(Stream.Null, System.IO.Compression.CompressionMode.Decompress);

    public ISoundDecoder OpenDecoder(Stream file)
    {
        file.Dispose();
        return new TricklingDecoder(this);
    }
}
