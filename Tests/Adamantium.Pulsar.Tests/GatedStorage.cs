namespace Adamantium.Pulsar.Tests;

/// <summary>A sound file in memory whose reads wait while it is shut, as a slow storage's do.</summary>
internal sealed class GatedStorage(byte[] file) : ISoundStorage
{
    /// <summary>Set: reads go on. Reset: they wait for it.</summary>
    public ManualResetEventSlim Gate { get; } = new(true);

    /// <summary>A read waits at the shut gate.</summary>
    public ManualResetEventSlim Waiting { get; } = new();

    public Stream Open() => new MemoryStream(file);

    public ISoundDecoder OpenDecoder(Stream file) => new GatedDecoder(SoundFile.Open(file), this);
}
