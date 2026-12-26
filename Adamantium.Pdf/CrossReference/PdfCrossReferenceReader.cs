using System;
using System.Collections.Generic;
using Adamantium.Pdf.Filters;
using Adamantium.Pdf.Objects;
using Adamantium.Pdf.Parsing;

namespace Adamantium.Pdf.CrossReference;

/// <summary>Reads the file's cross-reference from <c>startxref</c> back through <c>/Prev</c> (ISO 32000-2, 7.5.4,
/// 7.5.8): tables, streams and hybrid files with <c>/XRefStm</c>. Throws when it cannot, so the file is repaired.
/// </summary>
internal sealed class PdfCrossReferenceReader
{
    private static readonly HashSet<string> SectionKeys =
    [
        PdfKeys.Prev, PdfKeys.XRefStm, PdfKeys.Type, PdfKeys.W, PdfKeys.Index, PdfKeys.Length, PdfKeys.Filter,
        PdfKeys.DecodeParms, PdfKeys.DecodedLength,
    ];

    private readonly ReadOnlyMemory<byte> _data;
    private readonly PdfLexer _lexer;
    private readonly PdfObjectParser _parser;
    private readonly PdfDecodeLimits _limits;
    private readonly HashSet<int> _freeInSection = [];
    private bool _readingHidden;

    public PdfCrossReferenceReader(ReadOnlyMemory<byte> data, PdfDecodeLimits limits)
    {
        _data = data;
        _lexer = new PdfLexer(data);
        _parser = new PdfObjectParser(_lexer);
        _limits = limits;
    }

    /// <summary>Where <c>%PDF-</c> starts: offsets of a file with bytes before its header may count from there.
    /// </summary>
    public int HeaderOffset { get; private set; }

    public PdfCrossReference Read()
    {
        var span = _data.Span;
        HeaderOffset = Math.Max(0, span[..Math.Min(span.Length, 1024)].IndexOf(PdfKeywords.FileHeaderBytes));
        var startXref = span.LastIndexOf(PdfKeywords.StartXrefBytes);
        if (startXref < 0)
        {
            throw new PdfException("The file has no startxref.");
        }

        _lexer.Position = startXref + PdfKeywords.StartXref.Length;
        var offset = _lexer.Next();
        if (offset.Kind != PdfTokenKind.Integer)
        {
            throw new PdfException("startxref is not followed by an offset.");
        }

        var result = new PdfCrossReference(new PdfDictionary());
        var visited = new HashSet<long>();
        long next = offset.Integer;
        while (next >= 0 && visited.Add(next))
        {
            _freeInSection.Clear();
            var trailer = ReadSectionAt(next, result);
            if (trailer[PdfKeys.XRefStm] is PdfInteger hidden && visited.Add(hidden.Value))
            {
                _readingHidden = true;
                try
                {
                    ReadSectionAt(hidden.Value, result);
                }
                finally
                {
                    _readingHidden = false;
                }
            }

            MergeTrailer(result, trailer);
            next = trailer[PdfKeys.Prev] is PdfInteger previous ? previous.Value : -1;
        }

        if (result.Trailer[PdfKeys.Root] == null)
        {
            throw new PdfException("The trailer has no /Root.");
        }

        return result;
    }

    private static void MergeTrailer(PdfCrossReference result, PdfDictionary trailer)
    {
        foreach (var (key, value) in trailer)
        {
            if (!SectionKeys.Contains(key) && !result.Trailer.ContainsKey(key))
            {
                result.Trailer.Set(key, value);
            }
        }
    }

    private PdfDictionary ReadSectionAt(long offset, PdfCrossReference result)
    {
        return TryReadSection(offset, result)
               ?? TryReadSection(offset + HeaderOffset, result)
               ?? throw new PdfException("No cross-reference section at offset " + offset + ".");
    }

    private PdfDictionary TryReadSection(long offset, PdfCrossReference result)
    {
        if (offset < 0 || offset >= _data.Length)
        {
            return null;
        }

        _lexer.Position = (int)offset;
        var first = _lexer.Peek();
        if (first.IsKeyword(PdfKeywords.Xref))
        {
            _lexer.Position = first.End;
            return ReadTable(result);
        }

        if (first.Kind == PdfTokenKind.Integer)
        {
            var indirect = _parser.ReadIndirectObject((int)offset);
            if (indirect?.Value is PdfStream stream &&
                stream.Dictionary[PdfKeys.Type] is PdfName { Value: PdfObjectTypes.XRef })
            {
                ReadStream(stream, result);
                return stream.Dictionary;
            }
        }

        return null;
    }

    private PdfDictionary ReadTable(PdfCrossReference result)
    {
        while (true)
        {
            var token = _lexer.Next();
            if (token.IsKeyword(PdfKeywords.Trailer))
            {
                return _parser.ReadObject() as PdfDictionary
                       ?? throw new PdfException("The trailer is not a dictionary.");
            }

            var count = _lexer.Next();
            if (token.Kind != PdfTokenKind.Integer || count.Kind != PdfTokenKind.Integer || token.Integer < 0 ||
                count.Integer < 0 || token.Integer + count.Integer > int.MaxValue)
            {
                throw new PdfException("A cross-reference table is malformed.");
            }

            for (var i = 0; i < count.Integer; i++)
            {
                var offset = _lexer.Next();
                var generation = _lexer.Next();
                var kind = _lexer.Next();
                if (offset.Kind != PdfTokenKind.Integer || generation.Kind != PdfTokenKind.Integer ||
                    kind.Kind != PdfTokenKind.Keyword)
                {
                    throw new PdfException("A cross-reference table entry is malformed.");
                }

                var number = (int)(token.Integer + i);
                var clamped = (int)Math.Clamp(generation.Integer, 0, ushort.MaxValue);
                var entry = kind.Text == PdfKeywords.InUse
                    ? new PdfCrossReferenceEntry(PdfCrossReferenceEntryKind.InFile, offset.Integer, clamped)
                    : new PdfCrossReferenceEntry(PdfCrossReferenceEntryKind.Free, 0, clamped);
                if (result.AddOlder(number, entry) && entry.Kind == PdfCrossReferenceEntryKind.Free)
                {
                    _freeInSection.Add(number);
                }
            }
        }
    }

    private void ReadStream(PdfStream stream, PdfCrossReference result)
    {
        var dictionary = stream.Dictionary;
        if (dictionary[PdfKeys.W] is not PdfArray { Count: 3 } widths)
        {
            throw new PdfException("A cross-reference stream has no /W.");
        }

        Span<int> w = stackalloc int[3];
        for (var i = 0; i < 3; i++)
        {
            w[i] = widths[i] is PdfInteger width && width.Value is >= 0 and <= 8 ? (int)width.Value : -1;
            if (w[i] < 0)
            {
                throw new PdfException("A cross-reference stream's /W is malformed.");
            }
        }

        var rowLength = w[0] + w[1] + w[2];
        if (rowLength == 0)
        {
            return;
        }

        var data = PdfStreamDecoder.Decode(dictionary, stream.Data, PdfDirectResolver.Instance, _limits).Data;
        var ranges = new List<(long Start, long Count)>();
        if (dictionary[PdfKeys.Index] is PdfArray index)
        {
            for (var i = 0; i + 1 < index.Count; i += 2)
            {
                if (index[i] is PdfInteger start && index[i + 1] is PdfInteger count)
                {
                    ranges.Add((start.Value, count.Value));
                }
            }
        }
        else
        {
            ranges.Add((0, dictionary[PdfKeys.Size] is PdfInteger size ? size.Value : data.Length / rowLength));
        }

        var row = 0;
        foreach (var (start, count) in ranges)
        {
            for (long i = 0; i < count && (row + 1L) * rowLength <= data.Length; i++, row++)
            {
                var number = start + i;
                if (number < 0 || number > int.MaxValue)
                {
                    continue;
                }

                var at = row * rowLength;
                var type = w[0] == 0 ? 1 : Field(data, at, w[0]);
                var second = Field(data, at + w[0], w[1]);
                var third = Field(data, at + w[0] + w[1], w[2]);
                var entry = type switch
                {
                    1 => new PdfCrossReferenceEntry(PdfCrossReferenceEntryKind.InFile, second,
                        (int)Math.Clamp(third, 0, ushort.MaxValue)),
                    2 => new PdfCrossReferenceEntry(PdfCrossReferenceEntryKind.InObjectStream, 0, 0,
                        (int)Math.Clamp(second, 0, int.MaxValue), (int)Math.Clamp(third, 0, int.MaxValue)),
                    _ => new PdfCrossReferenceEntry(PdfCrossReferenceEntryKind.Free, 0,
                        (int)Math.Clamp(third, 0, ushort.MaxValue)),
                };
                if (_readingHidden && _freeInSection.Remove((int)number))
                {
                    result.Set((int)number, entry);
                }
                else
                {
                    result.AddOlder((int)number, entry);
                }
            }
        }
    }

    private static long Field(ReadOnlyMemory<byte> data, int at, int width)
    {
        return Field(data.Span, at, width);
    }

    private static long Field(ReadOnlySpan<byte> data, int at, int width)
    {
        long value = 0;
        for (var i = 0; i < width; i++)
        {
            value = (value << 8) | data[at + i];
        }

        return value;
    }
}
