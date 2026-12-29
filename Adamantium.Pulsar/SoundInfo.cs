namespace Adamantium.Pulsar;

/// <summary>What a player shows of a sound file.</summary>
/// <param name="Codec">As people name it: "WAV", "FLAC", "MP3", "Vorbis" or "Opus".</param>
/// <param name="Format">Its own, before it is mixed.</param>
/// <param name="Duration">Zero where the file does not say it, as a damaged one may not.</param>
/// <param name="Bitrate">Bits a second, of the whole file over its duration: as players show it; 0 where that is not
/// known.</param>
/// <param name="Tags">What the file says of what it holds: title, artist, album and the like.</param>
public sealed record SoundInfo(string Codec, AudioFormat Format, TimeSpan Duration, int Bitrate, SoundTags Tags)
{
    /// <summary>Of no length: a station's, which plays as it comes and is not sought in, or a live storage's
    /// (<see cref="ISoundStorage.IsLive"/>), sought by its decoder.</summary>
    public bool IsLive { get; init; }

    /// <summary>The station's name, as it says it; null where it does not, and of a file.</summary>
    public string Station { get; init; }

    /// <inheritdoc cref="Read(ISoundStorage)"/>
    public static SoundInfo Read(string path) => Read(new SoundFileStorage(path));

    /// <summary>Without decoding its samples, for a list of files to say what each is: what the file says of itself, and
    /// of an MP3 its frame headers, counted to the end.</summary>
    /// <exception cref="InvalidDataException">It is no sound file, or one that can not be read.</exception>
    public static SoundInfo Read(ISoundStorage storage) => Read(storage, out _);

    /// <summary>What the station at <paramref name="address"/> is - its codec, format, name, the bitrate it says, and the
    /// song of an Ogg station's tags - connected to for as long as its first frame takes to come, and let go: for a list
    /// of stations to say what each is before it plays.</summary>
    /// <param name="address">The station's stream, over http or https.</param>
    /// <param name="cancellation">Ends the connecting, as a list closed does.</param>
    /// <exception cref="ArgumentException">It is no http or https address.</exception>
    /// <exception cref="HttpRequestException">It could not be reached, or answered that it would not send.</exception>
    /// <exception cref="InvalidDataException">It sends what is not played: AAC, a list of addresses, no sound.</exception>
    /// <exception cref="IOException">It answered, then sent nothing in time, or broke off.</exception>
    /// <exception cref="OperationCanceledException">It was canceled, or did not answer in time.</exception>
    public static async Task<SoundInfo> ReadAsync(Uri address, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("A station is at an http or https address.", nameof(address));
        }

        Live.LiveConnection connection;
        try
        {
            connection = await Live.LiveConnection.OpenAsync(address, null, cancellation).ConfigureAwait(false);
        }
        catch (Live.StationRefusedException refused)
        {
            throw new InvalidDataException(refused.Message, refused);
        }

        using (connection)
        {
            using var decoder = await Live.LiveDecoder.OpenAsync(connection.Sound, cancellation).ConfigureAwait(false);
            return new SoundInfo(decoder.Codec, decoder.Format, TimeSpan.Zero, connection.Bitrate, decoder.Tags)
            {
                IsLive = true,
                Station = connection.Station,
            };
        }
    }

    /// <param name="storage">Where the file is.</param>
    /// <param name="length">The file's bytes.</param>
    internal static SoundInfo Read(ISoundStorage storage, out long length)
    {
        ArgumentNullException.ThrowIfNull(storage);
        var stream = storage.Open();
        // A live storage's: of no length, nor bytes to count - its stream may go only forward.
        if (storage.IsLive)
        {
            length = 0;
            using var live = storage.OpenDecoder(stream);
            return new SoundInfo(live.Codec, live.Format, TimeSpan.Zero, 0, live.Tags) { IsLive = true };
        }

        try
        {
            length = stream.Length - stream.Position;
        }
        catch
        {
            stream.Dispose();
            throw;
        }

        using var decoder = storage.OpenDecoder(stream);
        var duration = decoder.Frames > 0 ? decoder.Format.DurationOf(decoder.Frames) : TimeSpan.Zero;
        return new SoundInfo(decoder.Codec, decoder.Format, duration, BitrateOf(length, duration), decoder.Tags);
    }

    internal static int BitrateOf(long length, TimeSpan duration) =>
        duration > TimeSpan.Zero ? (int)Math.Round(length * 8 / duration.TotalSeconds) : 0;
}
