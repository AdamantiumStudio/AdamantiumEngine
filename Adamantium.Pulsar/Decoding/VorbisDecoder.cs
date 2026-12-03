namespace Adamantium.Pulsar.Decoding;

/// <summary>Vorbis I in Ogg: its three headers, then audio packets, decoded by <see cref="VorbisPacketDecoder"/>. Where
/// a sample is in the sound is known by the granule of the page a packet ends, so it reads from the stream's start,
/// after a seek and after a page lost alike: what it decodes waits until a granule says where it is. Samples before the
/// first granule's beginning are not the sound's, nor those past the last one's end.</summary>
internal sealed class VorbisDecoder : ISoundDecoder
{
    // A seek begins decoding this far back, in long blocks, so that its first sample is before the one sought.
    private const int SeekMargin = 2;

    private readonly OggStream _ogg;
    private readonly VorbisPacketDecoder _packets;
    private readonly int _channels;
    private readonly int _longBlock;
    private readonly int _audioPage;
    private readonly long _start;
    // Of the stream, where its sound ends: never, of one read forward.
    private readonly long _end;
    // Decoded from the first audio packet on, none lost.
    private bool _isFromStart;
    private readonly DecodedSamples _ready;
    // Of the stream, the next sample read.
    private long _position;

    /// <param name="ogg">At its first packet; disposed with it, or where it is refused.</param>
    public VorbisDecoder(OggStream ogg)
    {
        _ogg = ogg;
        try
        {
            // Each copied: the stream's next packet takes the room of the one before.
            var identification = NextHeader(1);
            var comments = NextHeader(3);
            var setup = NextHeader(5);
            _packets = new VorbisPacketDecoder(identification, comments, setup);
            Format = _packets.Format;
            _channels = Format.Channels;
            _longBlock = _packets.MostFramesPerPacket * 2;
            var read = VorbisComments.Read(comments.AsSpan(7));
            _audioPage = _ogg.NextPage;
            _ready = new DecodedSamples(_channels, _longBlock);

            // The first sample's place in the stream: what comes before 0 is not the sound's; a stream that begins
            // later begins there.
            Restart(_audioPage);
            if (!PlaceReady())
            {
                throw new InvalidDataException("The Vorbis stream is damaged: it has no audio its pages place.");
            }

            _start = Math.Max(0, _ready.At);
            // Read forward, as a station is, how long it is is not known: it plays on as long as it comes.
            Frames = _ogg.IsForward ? -1 : Math.Max(0, LastGranule() - _start);
            Loop = _ogg.IsForward ? null : read.LoopWithin(Frames);
            _end = _ogg.IsForward ? long.MaxValue : _start + Frames;
            Tags = read.Tags;
            _position = _start;
        }
        catch
        {
            _packets?.Dispose();
            _ogg.Dispose();
            throw;
        }
    }

    public AudioFormat Format { get; }

    public long Frames { get; }

    public SoundLoop? Loop { get; }

    public string Codec => "Vorbis";

    public SoundTags Tags { get; }

    /// <summary>Whether <paramref name="packet"/>, a first one, is Vorbis's identification.</summary>
    public static bool IsVorbis(ReadOnlySpan<byte> packet) => packet.Length >= 7 && packet[0] == 1 && packet[1..].StartsWith("vorbis"u8);

    public int Read(Span<float> samples)
    {
        var wanted = (int)Math.Min(samples.Length / _channels, _end - _position);
        var done = 0;
        while (done < wanted)
        {
            if (_ready.Count == 0 || !_ready.IsPlaced)
            {
                if (!DecodeNext())
                {
                    break;
                }

                continue;
            }

            done += _ready.Take(samples[(done * _channels)..], ref _position, wanted - done);
        }

        return done;
    }

    // From a page whose granule is enough before the one sought; the samples before it, decoded, passed by.
    public void Seek(long frame)
    {
        if (_ogg.IsForward)
        {
            throw new InvalidDataException("A Vorbis stream that comes as it plays is not sought in.");
        }

        if (frame < 0 || frame > Frames)
        {
            throw new InvalidDataException($"The Vorbis stream has no frame {frame}.");
        }

        var sample = _start + frame;
        var pages = _ogg.Pages;
        var after = _audioPage;
        for (var at = pages.Count - 1; at >= _audioPage; at--)
        {
            if (pages[at].Granule >= 0 && pages[at].Granule <= sample - SeekMargin * _longBlock)
            {
                after = at + 1;
                break;
            }
        }

        // From one that a packet begins and ends on, before the last: its own granule places what is decoded, which
        // the last's, that may cut the end, would not.
        var page = _audioPage;
        for (var at = Math.Min(after, pages.Count - 2); at > _audioPage; at--)
        {
            if (!pages[at].IsContinued && pages[at].Granule >= 0)
            {
                page = at;
                break;
            }
        }

        Restart(page);
        _position = sample;
    }

    public void Dispose()
    {
        _packets.Dispose();
        _ogg.Dispose();
    }

    private byte[] NextHeader(int type)
    {
        if (!_ogg.TryReadPacket(out var packet, out _, out _) || packet.Length < 7 || packet[0] != type ||
            !packet[1..].StartsWith("vorbis"u8))
        {
            throw new InvalidDataException("The Vorbis stream is damaged: its headers are not in their order.");
        }

        return packet.ToArray();
    }

    // Decoding begins at the first packet begun on a page, with no block before to overlap.
    private void Restart(int page)
    {
        _ogg.SeekToPage(page);
        _packets.Reset();
        _ready.Clear();
        _isFromStart = page == _audioPage;
    }

    // Decodes until the samples decoded are placed by a granule; false at the end.
    private bool PlaceReady()
    {
        while (!_ready.IsPlaced)
        {
            if (!DecodeNext())
            {
                return false;
            }
        }

        return true;
    }

    // The next packet's samples after those ready; false past the last packet.
    private bool DecodeNext()
    {
        if (!_ogg.TryReadPacket(out var packet, out var granule, out var afterLoss))
        {
            return false;
        }

        if (afterLoss)
        {
            // Read up to the loss, none are ready; those after it are placed again by the next granule.
            _packets.Reset();
            _ready.Clear();
            _isFromStart = false;
        }

        _ready.Add(_packets.Decode(packet, _ready.Reserve(_packets.MostFramesPerPacket)));
        var isLast = _ogg.CurrentPage.IsLast;
        if (granule < 0 || _ready.IsPlaced && isLast)
        {
            return true;
        }

        // The last sample of this packet's is the granule's: those ready end there. The last page's may say fewer
        // than its packets have, which cuts the stream's end (A.2); read from the stream's start with none placed
        // before, they begin at 0. After a page lost just before it, they are placed as if none were cut: up to what
        // was, early.
        _ready.Place(isLast && _isFromStart && granule < _ready.Count ? 0 : granule - _ready.Count);
        return true;
    }

    // Of the last page whole: a damaged one's could say any length.
    private long LastGranule()
    {
        var pages = _ogg.Pages;
        for (var at = pages.Count - 1; at >= 0; at--)
        {
            if (pages[at].Granule >= 0 && _ogg.IsWhole(at))
            {
                return pages[at].Granule;
            }
        }

        return 0;
    }
}
