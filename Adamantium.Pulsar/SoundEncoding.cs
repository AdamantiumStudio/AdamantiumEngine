namespace Adamantium.Pulsar;

/// <summary>How a sound is written to a file: its codec, named as <see cref="ISoundDecoder.Codec"/> names it, and its tags.</summary>
public sealed record SoundEncoding(string Codec)
{
    public static SoundEncoding Wav => new("WAV");

    public SoundTags Tags { get; init; }
}
