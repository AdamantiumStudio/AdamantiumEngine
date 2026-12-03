namespace Adamantium.Pulsar.Decoding;

/// <summary>Opus in Ogg (RFC 7845) at 48 kHz: its identification and comment headers, then each packet, decoded by
/// <see cref="OpusPacketDecoder"/>. The first pre-skip samples are not the sound's; a page's granule is where its last
/// packet ends, the last page's where the sound does. A seek decodes 80 ms before the sample sought, as 4.6 asks.
/// </summary>
internal sealed class OggOpusDecoder : ISoundDecoder
{
    private const int PreRoll = 3840;

    private readonly OggStream _ogg;
    private readonly int _channels;
    private readonly OpusPacketDecoder _packets;
    private readonly int _audioPage;
    // Of the stream, in granules: where its first packet begins, and where its sound does, after pre-skip; where it
    // ends, never of one read forward. Read forward, the first granule places them, as no page before is read.
    private readonly long _first;
    private readonly long _start;
    private readonly long _end;
    private readonly int _preSkip;
    private readonly DecodedSamples _ready;
    private long _position;
    private bool _isPlaced;
    // Read forward, the first granule was on the page right after the headers, by their numbers: the link is heard from
    // its beginning, pre-skip and all, not joined in its middle, as a station's listener is sent the headers and then
    // the page that plays now.
    private bool _isFromItsBeginning;
    private readonly uint _headersEnd;

    /// <param name="ogg">At its first packet; disposed with it, or where it is refused.</param>
    public OggOpusDecoder(OggStream ogg)
    {
        _ogg = ogg;
        try
        {
            // Whether it is of what is read, as the stream was chosen by; then what only damage makes wrong.
            if (!ogg.TryReadPacket(out var head, out _, out _) || !IsReadable(head))
            {
                throw new InvalidDataException(
                    "The Opus stream's identification header is of a version, a channel mapping or a number of channels not read.");
            }

            _packets = new OpusPacketDecoder(head);
            Format = _packets.Format;
            _channels = Format.Channels;
            if (!ogg.TryReadPacket(out var tags, out _, out _) || tags.Length < 8 || !tags.StartsWith("OpusTags"u8))
            {
                throw Damaged("its comment header is not after the identification");
            }

            var comments = VorbisComments.Read(tags[8..]);
            _audioPage = ogg.NextPage;
            _headersEnd = ogg.CurrentPage.Sequence;
            _preSkip = _packets.PreSkip;
            Tags = comments.Tags;
            _ready = new DecodedSamples(_channels, _packets.MostFramesPerPacket);
            if (ogg.IsForward)
            {
                // As long as it comes; placed by its first granule.
                Frames = -1;
                _end = long.MaxValue;
                Restart(_audioPage, -1);
            }
            else
            {
                _first = FirstGranule();
                _start = _first + _preSkip;
                Frames = Math.Max(0, LastGranule() - _start);
                Loop = comments.LoopWithin(Frames);
                _end = _start + Frames;
                Restart(_audioPage, _first);
                _position = _start;
                _isPlaced = true;
            }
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

    public string Codec => "Opus";

    public SoundTags Tags { get; }

    /// <summary>Whether <paramref name="packet"/>, a first one, is Opus's identification header.</summary>
    public static bool IsOpus(ReadOnlySpan<byte> packet) => OpusPacketDecoder.IsOpus(packet);

    /// <summary>Whether <paramref name="packet"/> is the identification header of a stream this reads: of a version
    /// before 16, mapping family 0 of one or two channels, or 1 or 255 of up to eight.</summary>
    public static bool IsReadable(ReadOnlySpan<byte> packet) => OpusPacketDecoder.IsReadable(packet);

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

            // Read forward, the sound begins where the first granule placed it, past the pre-skip of a link begun there.
            if (!_isPlaced)
            {
                _position = _ready.At + (_isFromItsBeginning ? _preSkip : 0);
                _isPlaced = true;
            }

            done += _ready.Take(samples[(done * _channels)..], ref _position, wanted - done);
        }

        return done;
    }

    // From a page that begins a packet, its granule before the sample sought by 80 ms at least.
    public void Seek(long frame)
    {
        if (_ogg.IsForward)
        {
            throw new InvalidDataException("An Opus stream that comes as it plays is not sought in.");
        }

        if (frame < 0 || frame > Frames)
        {
            throw new InvalidDataException($"The Opus stream has no frame {frame}.");
        }

        var sample = _start + frame;
        var pages = _ogg.Pages;
        var page = _audioPage;
        var start = _first;
        // Checked once it is found by the granules: only that page is read.
        for (var at = pages.Count - 1; at > _audioPage; at--)
        {
            if (!pages[at].IsContinued && GranuleBefore(at, false) is var before and >= 0 && before <= sample - PreRoll &&
                GranuleBefore(at) >= 0)
            {
                page = at;
                start = before;
                break;
            }
        }

        Restart(page, start);
        _position = sample;
    }

    public void Dispose()
    {
        _packets.Dispose();
        _ogg.Dispose();
    }

    // Decoding from the first packet that begins on the page, with the decoders as at the beginning: placed at
    // <paramref name="start"/>, where the page before ended, the stream's start for the first; -1 to be placed by the
    // next granule.
    private void Restart(int page, long start)
    {
        _ogg.SeekToPage(page);
        _packets.Reset();
        _ready.Clear();
        if (start >= 0)
        {
            _ready.Place(start);
        }
    }

    // The next packet's samples after those ready; false past the last.
    private bool DecodeNext()
    {
        if (!_ogg.TryReadPacket(out var packet, out var granule, out var afterLoss))
        {
            return false;
        }

        if (afterLoss)
        {
            // Placed again by the next granule.
            _ready.Clear();
        }

        var count = _packets.Decode(packet, _ready.Reserve(_packets.MostFramesPerPacket));
        if (count == 0)
        {
            return true;
        }

        _ready.Add(count);
        if (!_ready.IsPlaced && granule >= 0)
        {
            // The last page's granule may cut the end; where it begins a packet, its packets begin where the page
            // before ended - by that one's granule, a damaged page's too where it is between where they would begin
            // cut and not. A continued one's, after a loss, are placed as if none were cut.
            // Read forward, no page before is kept to say it.
            var info = _ogg.CurrentPage;
            _isFromItsBeginning = _ogg.IsForward && info.Sequence == _headersEnd + 1;
            var before = info.IsLast && !info.IsContinued && !_ogg.IsForward ? GranuleBefore(_ogg.NextPage - 1, false) : -1;
            _ready.Place(before > granule - _ready.Count && before <= granule ? before : granule - _ready.Count);
        }

        return true;
    }

    // 4.5: the first page's granule less its packets' samples; 0 where that page is the last and has fewer, or is
    // damaged, as an encoder's stream begins.
    private long FirstGranule()
    {
        _ogg.SeekToPage(_audioPage);
        long samples = 0;
        while (_ogg.TryReadPacket(out var packet, out var granule, out var afterLoss))
        {
            if (afterLoss)
            {
                return 0;
            }

            samples += Math.Max(0, OpusDecoder.SamplesOf(packet));
            if (granule >= 0)
            {
                var start = granule - samples;
                if (start < 0 && !_ogg.CurrentPage.IsLast)
                {
                    throw Damaged("its first page says fewer samples than its packets have");
                }

                return Math.Max(0, start);
            }
        }

        throw Damaged("it has no audio its pages place");
    }

    // Of the nearest page before with a granule: the granule, as its header says; -1 where a page between them is not
    // there, by their numbers, or where that page is not whole, when asked to check, as a damaged one's could be
    // anything. Before the first audio page, the stream's start.
    private long GranuleBefore(int page, bool isChecked = true)
    {
        var pages = _ogg.Pages;
        for (var at = page - 1; at >= _audioPage; at--)
        {
            if (pages[at].Sequence + 1 != pages[at + 1].Sequence)
            {
                return -1;
            }

            if (pages[at].Granule >= 0)
            {
                return !isChecked || _ogg.IsWhole(at) ? pages[at].Granule : -1;
            }
        }

        return _first;
    }

    // Of the last page whole: a damaged one's could say any length.
    private long LastGranule()
    {
        var pages = _ogg.Pages;
        for (var at = pages.Count - 1; at >= _audioPage; at--)
        {
            if (pages[at].Granule >= 0 && _ogg.IsWhole(at))
            {
                return pages[at].Granule;
            }
        }

        return _first;
    }

    private static InvalidDataException Damaged(string how) => new($"The Opus stream is damaged: {how}.");
}
