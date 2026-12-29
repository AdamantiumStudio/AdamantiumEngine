using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Live;

/// <summary>A sound decoded as it comes - a station's: of MP3, or Ogg of Vorbis or Opus, its chain's links one after
/// another. How long it is is not known, and it is not sought in. Its decoder never waits for the stream; this does,
/// holding no thread meanwhile, as a page in a browser has none to spare.</summary>
internal sealed class LiveDecoder : IDisposable
{
    private readonly ForwardReader _reader;
    private readonly ISoundDecoder _decoder;

    private LiveDecoder(ForwardReader reader, ISoundDecoder decoder)
    {
        _reader = reader;
        _decoder = decoder;
    }

    public AudioFormat Format => _decoder.Format;

    public string Codec => _decoder.Codec;

    /// <summary>What plays now, where the stream itself says it: an Ogg station does, a link of its chain each song.
    /// </summary>
    public SoundTags Tags => _decoder.Tags;

    /// <summary>Waits until enough of the stream came to say what it is. It disposes the stream with itself.</summary>
    /// <exception cref="InvalidDataException">It is no stream of sound that can be played as it comes; the stream is
    /// disposed, as it is by any other failure.</exception>
    public static async Task<LiveDecoder> OpenAsync(Stream stream, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var reader = new ForwardReader(stream);
        try
        {
            reader.Mark();
            ISoundDecoder decoder;
            while (!TryOpen(reader, out decoder))
            {
                await reader.FillAsync(cancellation).ConfigureAwait(false);
            }

            reader.Unmark();
            return new LiveDecoder(reader, decoder);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <summary>The next frames, as many as came of those that fit, waited for where none did; 0 once the sound ended.
    /// </summary>
    public async ValueTask<int> ReadAsync(Memory<float> samples, CancellationToken cancellation = default)
    {
        while (true)
        {
            var got = _decoder.Read(samples.Span);
            if (got > 0 || !_reader.IsShort)
            {
                return got;
            }

            await _reader.FillAsync(cancellation).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        _decoder.Dispose();
        _reader.Dispose();
    }

    private static bool TryOpen(ForwardReader reader, out ISoundDecoder decoder)
    {
        reader.Rewind();
        decoder = null;
        if (!reader.Has(4) && reader.IsShort)
        {
            return false;
        }

        var signature = reader.Ahead(4);
        if (signature.SequenceEqual("RIFF"u8) || signature.SequenceEqual("fLaC"u8))
        {
            throw new InvalidDataException("A WAV or FLAC stream is not played as it comes.");
        }

        var isOgg = signature.SequenceEqual("OggS"u8);
        if (isOgg && !OggStream.IsBeginningAhead(reader))
        {
            return false;
        }

        try
        {
            decoder = isOgg ? new OggChainDecoder(reader) : new Mp3StreamDecoder(reader);
            return true;
        }
        catch (InvalidDataException) when (reader.IsShort && reader.Marked < ForwardReader.LongestBeginning)
        {
            // Too little of it came to say what it is: from the beginning again, once more did.
            return false;
        }
    }
}
