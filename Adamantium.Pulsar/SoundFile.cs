using Adamantium.Pulsar.Decoding;
using Adamantium.Pulsar.Encoders;

namespace Adamantium.Pulsar;

/// <summary>Sound files: WAV, FLAC, MP3, and Ogg of Vorbis, Opus or FLAC, told apart by how they begin; written as WAV, MP3 or Ogg Vorbis.</summary>
public static class SoundFile
{
    private const int FirstRead = 1 << 16;
    private const int WriteFrames = 1 << 14;

    /// <summary>An encoder writing a file of the format to the stream from its position; it disposes the stream with itself,
    /// and so does a failure to make it.</summary>
    /// <exception cref="ArgumentException">The stream can not be written, or the format has no channels.</exception>
    /// <exception cref="NotSupportedException">The encoding's codec, or the format in it, is not one written.</exception>
    public static ISoundEncoder Create(Stream stream, AudioFormat format, SoundEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            ArgumentNullException.ThrowIfNull(encoding);
            if (!stream.CanWrite)
            {
                throw new ArgumentException("The stream can not be written.", nameof(stream));
            }

            if (format.Channels <= 0)
            {
                throw new ArgumentException("The format has no channels.", nameof(format));
            }

            return encoding.Codec switch
            {
                "WAV" => new WavEncoder(stream, format, encoding.Tags),
                "MP3" => new Mp3Encoder(stream, format, encoding),
                "Vorbis" => new VorbisEncoder(stream, format, encoding),
                _ => throw new NotSupportedException($"Sound files of {encoding.Codec} are not written."),
            };
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Writes the whole sound to the stream as a file of the encoding; the stream is disposed, whatever comes.</summary>
    /// <exception cref="ArgumentException">The stream can not be written, or the sound has no channels.</exception>
    /// <exception cref="NotSupportedException">The encoding's codec, or the sound's format in it, is not one written.
    /// </exception>
    public static void Write(Stream stream, SoundData sound, SoundEncoding encoding)
    {
        if (sound == null)
        {
            stream?.Dispose();
            throw new ArgumentNullException(nameof(sound));
        }

        using var encoder = Create(stream, sound.Format, encoding);
        var samples = sound.AsSpan();
        var step = WriteFrames * sound.Format.Channels;
        for (var at = 0; at < samples.Length; at += step)
        {
            encoder.Write(samples.Slice(at, Math.Min(step, samples.Length - at)));
        }

        encoder.Finish();
    }

    /// <summary>The decoder of the file at the stream's position, which it seeks in, and disposes with itself.</summary>
    /// <exception cref="InvalidDataException">It is no sound file, or one that can not be read; the stream is disposed.
    /// </exception>
    public static ISoundDecoder Open(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            var start = stream.Position;
            Span<byte> signature = stackalloc byte[4];
            var read = stream.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false);
            stream.Position = start;
            if (read == signature.Length)
            {
                if (signature.SequenceEqual("RIFF"u8))
                {
                    return new WavDecoder(stream);
                }

                if (signature.SequenceEqual("fLaC"u8))
                {
                    return new FlacDecoder(stream);
                }

                if (signature.SequenceEqual("OggS"u8))
                {
                    return OggFile.Open(stream);
                }

                // Some begin by zeros before the first frame.
                if (signature.StartsWith("ID3"u8) || Mp3FrameHeader.TryRead(signature, out _) ||
                    signature.IndexOfAnyExcept((byte)0) < 0)
                {
                    return new Mp3Decoder(stream);
                }
            }

            throw new InvalidDataException("It is no WAV, FLAC, MP3 or Ogg file.");
        }
        catch (EndOfStreamException e)
        {
            stream.Dispose();
            throw new InvalidDataException("The sound file is cut short.", e);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>The decoder of a stream read only forward, as it comes - a station's: of MP3, or Ogg of Vorbis or Opus,
    /// its chain's links one after another; how long it is is not known, and it is not sought in. It disposes the
    /// stream with itself.</summary>
    /// <exception cref="InvalidDataException">It is no stream of sound that can be played as it comes; the stream is
    /// disposed.</exception>
    internal static ISoundDecoder OpenForward(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var reader = new ForwardReader(stream);
        try
        {
            if (reader.Has(4) && (reader.Ahead(4).SequenceEqual("RIFF"u8) || reader.Ahead(4).SequenceEqual("fLaC"u8)))
            {
                throw new InvalidDataException("A WAV or FLAC stream is not played as it comes.");
            }

            if (reader.Has(4) && reader.Ahead(4).SequenceEqual("OggS"u8))
            {
                return new OggChainDecoder(reader);
            }

            return new Mp3StreamDecoder(reader);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <summary>The whole of the file.</summary>
    /// <exception cref="InvalidDataException">It is no sound file, or one that can not be read.</exception>
    public static SoundData Read(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Read(new MemoryStream(file, writable: false));
    }

    /// <summary>The whole of the file at the stream's position; the stream is disposed.</summary>
    /// <exception cref="InvalidDataException">It is no sound file, or one that can not be read.</exception>
    public static SoundData Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return Read(Open(stream.CanSeek ? stream : CopyOf(stream)));
    }

    /// <summary>All <paramref name="decoder"/> reads, from where it is; the decoder is disposed.</summary>
    /// <exception cref="InvalidDataException">It can not be read.</exception>
    internal static SoundData Read(ISoundDecoder decoder)
    {
        using var disposed = decoder;
        var channels = decoder.Format.Channels;
        var most = Math.Min(Sound.MostFrames, Array.MaxLength / channels);
        if (decoder.Frames > most)
        {
            throw TooLong();
        }

        // As long as it says it is, if that is what comes: a damaged one may say anything.
        var frames = (int)Math.Min(decoder.Frames < 0 ? FirstRead : decoder.Frames, FirstRead);
        var samples = new float[frames * channels];
        var read = 0;
        while (true)
        {
            read += decoder.Read(samples.AsSpan(read * channels));
            if (read < frames || read == decoder.Frames)
            {
                break;
            }

            if (frames == most)
            {
                throw TooLong();
            }

            frames = (int)Math.Min(frames * 2L, decoder.Frames < 0 ? most : decoder.Frames);
            Array.Resize(ref samples, frames * channels);
        }

        if (read == 0)
        {
            throw new InvalidDataException("The sound file has no samples.");
        }

        Array.Resize(ref samples, read * channels);
        // One of unknown length may say a loop past its end.
        return new SoundData(decoder.Format, samples, decoder.Loop is { } loop && loop.End <= read ? loop : null)
        {
            Codec = decoder.Codec,
            Tags = decoder.Tags,
        };
    }

    private static MemoryStream CopyOf(Stream stream)
    {
        using (stream)
        {
            var copy = new MemoryStream();
            stream.CopyTo(copy);
            copy.Position = 0;
            return copy;
        }
    }

    private static InvalidDataException TooLong() => new("The sound file is too long to be held in memory.");
}
