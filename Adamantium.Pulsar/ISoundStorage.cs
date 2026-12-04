namespace Adamantium.Pulsar;

/// <summary>Where a <see cref="StreamedSound"/> is read from, and how.</summary>
public interface ISoundStorage
{
    /// <summary>The sound file anew, from its beginning: each voice reads one of its own. The stream seeks. Called on a
    /// thread of the engine's.</summary>
    Stream Open();

    /// <summary>What reads the samples of <paramref name="file"/>, a stream <see cref="Open"/> gave: a sound file's
    /// decoder, by what the file says it is. A storage whose sound is held inside a file of another kind - one track of
    /// several - gives a decoder of its own. Called on a thread of the engine's.</summary>
    /// <exception cref="InvalidDataException">It is no sound file, or one that can not be read.</exception>
    ISoundDecoder OpenDecoder(Stream file) => SoundFile.Open(file);

    /// <summary>Its sound goes on as long as it is read - a live stream's -: no end is known, and it is never read whole.
    /// A read of its decoder that gives fewer frames than asked is no end: more come later, as a station's do. Its
    /// <see cref="AudioPlayback"/> says no length, and it is sought by its decoder.</summary>
    bool IsLive => false;
}
