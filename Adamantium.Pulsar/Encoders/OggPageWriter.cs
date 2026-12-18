using System.Buffers.Binary;
using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>Packets into the pages of one Ogg stream (RFC 3533): up to 255 segments a page, a packet ended by a segment
/// shorter than 255; each page's granule that of the last packet ending on it, -1 where none does; its checksum. The
/// first page begins the stream. A page is closed when it holds a few kilobytes or when asked, and written only once
/// the next packet comes, so that the one <see cref="Finish"/> writes is marked the last.</summary>
internal sealed class OggPageWriter(Stream stream, uint serial)
{
    private const int HeaderLength = 27;
    private const int MostSegments = 255;
    private const int FullBody = 4096;
    private const byte Continued = 1;
    private const byte First = 2;
    private const byte Last = 4;

    private readonly byte[] _page = new byte[HeaderLength + MostSegments + MostSegments * 255];
    private readonly byte[] _body = new byte[MostSegments * 255];
    private readonly byte[] _segments = new byte[MostSegments];
    private int _segmentCount;
    private int _bodyLength;
    private long _granule = -1;
    private bool _isContinued;
    private bool _isClosed;
    private bool _isFirstWritten;
    private uint _sequence;
    private long _written;

    /// <summary>Adds a packet that ends at <paramref name="granule"/>.</summary>
    public void Write(ReadOnlySpan<byte> packet, long granule)
    {
        if (_segmentCount > 0 && (_isClosed || _bodyLength >= FullBody))
        {
            WritePage(false);
        }

        var offset = 0;
        while (true)
        {
            if (_segmentCount == MostSegments)
            {
                WritePage(false);
                _isContinued = offset > 0;
            }

            var taken = Math.Min(255, packet.Length - offset);
            _segments[_segmentCount++] = (byte)taken;
            packet.Slice(offset, taken).CopyTo(_body.AsSpan(_bodyLength));
            _bodyLength += taken;
            offset += taken;
            if (taken < 255)
            {
                break;
            }
        }

        _granule = granule;
    }

    /// <summary>The bytes of the pages so far, the one still open too.</summary>
    public long Length => _written + (_segmentCount > 0 ? HeaderLength + _segmentCount + _bodyLength : 0);

    /// <summary>The next packet begins a page.</summary>
    public void ClosePage() => _isClosed = true;

    /// <summary>Writes the last page.</summary>
    public void Finish()
    {
        if (_segmentCount > 0 || !_isFirstWritten)
        {
            WritePage(true);
        }

        stream.Flush();
    }

    private void WritePage(bool isLast)
    {
        var header = _page.AsSpan(0, HeaderLength);
        "OggS"u8.CopyTo(header);
        header[4] = 0;
        header[5] = (byte)((_isContinued ? Continued : 0) | (_isFirstWritten ? 0 : First) | (isLast ? Last : 0));
        BinaryPrimitives.WriteInt64LittleEndian(header[6..], _granule);
        BinaryPrimitives.WriteUInt32LittleEndian(header[14..], serial);
        BinaryPrimitives.WriteUInt32LittleEndian(header[18..], _sequence++);
        BinaryPrimitives.WriteUInt32LittleEndian(header[22..], 0);
        header[26] = (byte)_segmentCount;
        _segments.AsSpan(0, _segmentCount).CopyTo(_page.AsSpan(HeaderLength));
        _body.AsSpan(0, _bodyLength).CopyTo(_page.AsSpan(HeaderLength + _segmentCount));
        var page = _page.AsSpan(0, HeaderLength + _segmentCount + _bodyLength);
        BinaryPrimitives.WriteUInt32LittleEndian(page[22..], OggChecksum.Of(page));
        stream.Write(page);
        _written += page.Length;
        _isFirstWritten = true;
        _segmentCount = 0;
        _bodyLength = 0;
        _granule = -1;
        _isContinued = false;
        _isClosed = false;
    }
}
