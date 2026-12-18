namespace Adamantium.Pulsar;

/// <summary>How a sound is written to a file: its codec, named as <see cref="ISoundDecoder.Codec"/> names it, its
/// bitrate in kilobits a second where the codec has one - 0 for the codec's own choice, the nearest the format has to
/// the one asked otherwise - and its tags.</summary>
public sealed record SoundEncoding(string Codec)
{
    public static SoundEncoding Wav => new("WAV");

    public static SoundEncoding Mp3 => new("MP3");

    public int Bitrate { get; init; }

    public SoundTags Tags { get; init; }
}
