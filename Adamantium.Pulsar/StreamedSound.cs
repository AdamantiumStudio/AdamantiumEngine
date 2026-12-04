namespace Adamantium.Pulsar;

/// <summary>A sound read while it plays: music, speech, what is long. A voice of it begins once its first part was read.
/// One of a live storage (<see cref="ISoundStorage.IsLive"/>) is of no length, as a station's: a voice of it ends after
/// <see cref="Sound.MostFrames"/> frames - six hours at 48 kHz -, and waits where its decoder has nothing yet.</summary>
public sealed class StreamedSound : Sound
{
    private readonly bool _isLive;

    private StreamedSound(ISoundStorage storage, ISoundDecoder decoder, bool isLive)
        : base(decoder.Format, isLive ? MostFrames : decoder.Frames, isLive ? null : decoder.Loop)
    {
        Storage = storage;
        _isLive = isLive;
        Codec = decoder.Codec;
        Tags = decoder.Tags;
    }

    internal ISoundStorage Storage { get; }

    /// <summary>Its storage is live: it says no length.</summary>
    internal bool IsLive => _isLive;

    internal override bool IsStreamed => true;

    internal override bool ComesOn => _isLive;

    internal override ISoundDecoder OpenDecoder() => Storage.OpenDecoder(Storage.Open());

    /// <summary>Reads what the file says of itself, and leaves the samples.</summary>
    /// <exception cref="InvalidDataException">It is no sound file, or one that can not be streamed.</exception>
    public static StreamedSound Open(ISoundStorage storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        using var decoder = storage.OpenDecoder(storage.Open());
        if (storage.IsLive)
        {
            return new StreamedSound(storage, decoder, isLive: true);
        }

        return decoder.Frames switch
        {
            <= 0 => throw new InvalidDataException("The sound file does not say how long it is: it can not be streamed."),
            > MostFrames => throw new InvalidDataException($"The sound file is of more than {MostFrames} frames."),
            _ => new StreamedSound(storage, decoder, isLive: false),
        };
    }
}
