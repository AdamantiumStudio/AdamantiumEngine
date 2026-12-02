namespace Adamantium.Pulsar.Tests;

/// <summary>A sound file contained in a file of another kind - after a header of its own - that only its storage knows
/// how to read.</summary>
internal sealed class ContainedStorage(byte[] sound) : ISoundStorage
{
    private static readonly byte[] Header = "CONTAINER-------"u8.ToArray();

    public Stream Open() => new MemoryStream([.. Header, .. sound], writable: false);

    public ISoundDecoder OpenDecoder(Stream file)
    {
        file.Position += Header.Length;
        return SoundFile.Open(new ContainedStream(file));
    }
}
