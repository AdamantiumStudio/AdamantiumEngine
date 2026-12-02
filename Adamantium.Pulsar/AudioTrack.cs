namespace Adamantium.Pulsar;

/// <summary>A sound in an <see cref="AudioPlayer"/>'s list: a file, or a station at its address; where it is, and what it
/// is called until its tags, or the station, say. What it is - title, format, length - the player reads and keeps.
/// </summary>
public sealed class AudioTrack
{
    /// <summary>A file on the disk, named by its file until its tags are read.</summary>
    public AudioTrack(string path)
        : this(new SoundFileStorage(path), Path.GetFileNameWithoutExtension(path))
    {
    }

    /// <param name="storage">Where the sound's bytes are read from.</param>
    /// <param name="name">What it is called until its tags say otherwise.</param>
    public AudioTrack(ISoundStorage storage, string name)
    {
        ArgumentNullException.ThrowIfNull(storage);
        Storage = storage;
        Name = name ?? string.Empty;
    }

    /// <summary>A station, which plays as it comes: an Icecast or SHOUTcast stream of MP3, Ogg Vorbis or Opus.</summary>
    /// <param name="address">Its stream, over http or https.</param>
    /// <param name="name">What it is called; where null, the name the station says once read, its host until then.
    /// </param>
    /// <exception cref="ArgumentException">It is no http or https address.</exception>
    public AudioTrack(Uri address, string name = null)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("A station is at an http or https address.", nameof(address));
        }

        Address = address;
        IsNamed = name != null;
        Name = name ?? address.Host;
    }

    /// <summary>Of a file; null of a station.</summary>
    public ISoundStorage Storage { get; }

    /// <summary>Of a station; null of a file.</summary>
    public Uri Address { get; }

    /// <summary>A station's: of no length, played as it comes.</summary>
    public bool IsLive => Address != null;

    public string Name { get; }

    /// <summary>A station given its name: the one it says does not replace it.</summary>
    internal bool IsNamed { get; }

    public override string ToString() => Name;
}
