namespace Adamantium.Pulsar;

/// <summary>How a sound is written to a file: its codec, named as <see cref="ISoundDecoder.Codec"/> names it, and its
/// tags. Where the codec has a bitrate, <see cref="Bitrate"/> in kilobits a second holds it - constant at the nearest the
/// format has for MP3, on average for Vorbis - and 0 lets it follow the sound, spending what <see cref="Quality"/>, 0 to
/// 1, asks.
/// </summary>
public sealed record SoundEncoding(string Codec)
{
    public static SoundEncoding Wav => new("WAV");

    public static SoundEncoding Mp3 => new("MP3");

    public static SoundEncoding Vorbis => new("Vorbis");

    public int Bitrate { get; init; }

    public float Quality { get; init; } = 0.6f;

    public SoundTags Tags { get; init; }
}
