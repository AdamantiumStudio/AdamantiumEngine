using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Adamantium.Core.Compression;

/// <summary>One Brotli stream being decoded: its headers and prefix codes (RFC 7932 3, 9).</summary>
internal ref partial struct BrotliDecoder
{
    private const int BlockCountAlphabet = 26;
    private const int CodeLengthAlphabet = 18;

    private readonly int _maximumLength;
    private BrotliBitReader _reader;
    private byte[] _output;
    private int _written;
    private int _windowSize;
    private int _distance0;
    private int _distance1;
    private int _distance2;
    private int _distance3;

    public BrotliDecoder(ReadOnlySpan<byte> input, int maximumLength)
    {
        _reader = new BrotliBitReader(input);
        _maximumLength = Math.Min(maximumLength, Array.MaxLength);
        _output = GC.AllocateUninitializedArray<byte>((int)Math.Min(Math.Max(input.Length * 4L, 256), _maximumLength));
        _distance0 = 4;
        _distance1 = 11;
        _distance2 = 15;
        _distance3 = 16;
    }

    private static ReadOnlySpan<byte> CodeLengthOrder => [1, 2, 3, 4, 0, 5, 17, 6, 16, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    private static ReadOnlySpan<int> BlockCountBase =>
        [1, 5, 9, 13, 17, 25, 33, 41, 49, 65, 81, 97, 113, 145, 177, 209, 241, 305, 369, 497, 753, 1265, 2289, 4337, 8433, 16625];

    private static ReadOnlySpan<byte> BlockCountExtra =>
        [2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 6, 6, 7, 8, 9, 10, 11, 12, 13, 24];

    /// <summary>Decodes the whole stream.</summary>
    public byte[] Decode()
    {
        _windowSize = (1 << ReadWindowBits()) - 16;
        while (true)
        {
            var isLast = _reader.ReadBits(1) == 1;
            if (isLast && _reader.ReadBits(1) == 1)
            {
                break;
            }

            var nibbles = _reader.ReadBits(2);
            if (nibbles == 3)
            {
                SkipMetadata();
                if (isLast)
                {
                    break;
                }

                continue;
            }

            var length = ReadMetaBlockLength(nibbles + 4);
            var isUncompressed = !isLast && _reader.ReadBits(1) == 1;
            _reader.CheckEnd();
            Reserve(length);
            if (isUncompressed)
            {
                _reader.Align();
                _reader.ReadBytes(_output.AsSpan(_written, length));
                _written += length;
                continue;
            }

            DecodeMetaBlock(length);
            _reader.CheckEnd();
            if (isLast)
            {
                break;
            }
        }

        _reader.Align();
        _reader.CheckEnd();
        return _written == _output.Length ? _output : CopyOf(_output.AsSpan(0, _written));
    }

    /// <summary>The exception of data that is not a Brotli stream, telling <paramref name="what"/> in it is not.</summary>
    internal static InvalidDataException Invalid(string what) => new($"The Brotli data is not valid: {what}.");

    private int ReadWindowBits()
    {
        if (_reader.ReadBits(1) == 0)
        {
            return 16;
        }

        var bits = _reader.ReadBits(3);
        if (bits != 0)
        {
            return 17 + bits;
        }

        bits = _reader.ReadBits(3);
        if (bits == 1)
        {
            throw Invalid("a window size of the large-window extension");
        }

        return bits == 0 ? 17 : 8 + bits;
    }

    private int ReadMetaBlockLength(int nibbles)
    {
        var length = 0;
        for (var index = 0; index < nibbles; index++)
        {
            var nibble = _reader.ReadBits(4);
            if (index == nibbles - 1 && nibbles > 4 && nibble == 0)
            {
                throw Invalid("a meta-block length with a needless last nibble");
            }

            length |= nibble << (4 * index);
        }

        return length + 1;
    }

    private void SkipMetadata()
    {
        if (_reader.ReadBits(1) != 0)
        {
            throw Invalid("a reserved bit set");
        }

        var bytes = _reader.ReadBits(2);
        var length = 0;
        for (var index = 0; index < bytes; index++)
        {
            var value = _reader.ReadBits(8);
            if (index == bytes - 1 && bytes > 1 && value == 0)
            {
                throw Invalid("a metadata length with a needless last byte");
            }

            length |= value << (8 * index);
        }

        _reader.Align();
        _reader.SkipBytes(bytes > 0 ? length + 1 : 0);
    }

    private void Reserve(int length)
    {
        if (length > _maximumLength - _written)
        {
            throw Invalid($"more than the {_maximumLength} bytes it may unpack to");
        }

        if (length > _output.Length - _written)
        {
            var size = Math.Max((long)_output.Length * 2, (long)_written + length);
            var grown = GC.AllocateUninitializedArray<byte>((int)Math.Min(size, _maximumLength));
            _output.AsSpan(0, _written).CopyTo(grown);
            _output = grown;
        }
    }

    private static byte[] CopyOf(ReadOnlySpan<byte> bytes)
    {
        var copy = GC.AllocateUninitializedArray<byte>(bytes.Length);
        bytes.CopyTo(copy);
        return copy;
    }

    private int ReadCount256()
    {
        if (_reader.ReadBits(1) == 0)
        {
            return 1;
        }

        var bits = _reader.ReadBits(3);
        return bits == 0 ? 2 : (1 << bits) + 1 + _reader.ReadBits(bits);
    }

    private BrotliBlockCategory ReadBlockCategory()
    {
        var category = new BrotliBlockCategory { Types = ReadCount256(), Previous = 1, Remaining = 1 << 28 };
        if (category.Types >= 2)
        {
            category.TypeCode = ReadPrefixCode(category.Types + 2);
            category.CountCode = ReadPrefixCode(BlockCountAlphabet);
            category.Remaining = ReadBlockCount(category.CountCode);
        }

        return category;
    }

    private void SwitchBlock(ref BrotliBlockCategory category)
    {
        var symbol = _reader.ReadSymbol(category.TypeCode);
        var type = symbol switch
        {
            0 => category.Previous,
            1 => category.Type + 1,
            _ => symbol - 2,
        };
        if (type >= category.Types)
        {
            type -= category.Types;
        }

        category.Previous = category.Type;
        category.Type = type;
        category.Remaining = ReadBlockCount(category.CountCode);
    }

    private int ReadBlockCount(in PrefixCode code)
    {
        var symbol = _reader.ReadSymbol(code);
        return BlockCountBase[symbol] + _reader.ReadBits(BlockCountExtra[symbol]);
    }

    private PrefixCode[] ReadPrefixCodes(int count, int alphabetSize)
    {
        var codes = new PrefixCode[count];
        for (var index = 0; index < count; index++)
        {
            codes[index] = ReadPrefixCode(alphabetSize);
        }

        return codes;
    }

    private PrefixCode ReadPrefixCode(int alphabetSize)
    {
        var skip = _reader.ReadBits(2);
        return skip == 1 ? ReadSimplePrefixCode(alphabetSize) : ReadComplexPrefixCode(alphabetSize, skip);
    }

    private PrefixCode ReadSimplePrefixCode(int alphabetSize)
    {
        var bits = 0;
        while (1 << bits < alphabetSize)
        {
            bits++;
        }

        var count = _reader.ReadBits(2) + 1;
        Span<int> symbols = stackalloc int[4];
        for (var index = 0; index < count; index++)
        {
            symbols[index] = _reader.ReadBits(bits);
            if (symbols[index] >= alphabetSize)
            {
                throw Invalid("a symbol beyond its alphabet");
            }

            if (symbols[..index].Contains(symbols[index]))
            {
                throw Invalid("a symbol given twice");
            }
        }

        if (count == 1)
        {
            return CodeOf([new PrefixCodeWord(0, 0, symbols[0])]);
        }

        ReadOnlySpan<int> listed = count switch
        {
            2 => [1, 1],
            3 => [1, 2, 2],
            _ => _reader.ReadBits(1) == 0 ? [2, 2, 2, 2] : [1, 2, 3, 3],
        };
        var lengths = new int[alphabetSize];
        for (var index = 0; index < count; index++)
        {
            lengths[symbols[index]] = listed[index];
        }

        return Canonical(lengths);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private PrefixCode ReadComplexPrefixCode(int alphabetSize, int skip)
    {
        Span<int> codeLengthLengths = stackalloc int[CodeLengthAlphabet];
        var space = 32;
        var codes = 0;
        var only = 0;
        for (var index = skip; index < CodeLengthAlphabet && space > 0; index++)
        {
            var length = ReadCodeLengthLength();
            codeLengthLengths[CodeLengthOrder[index]] = length;
            if (length != 0)
            {
                space -= 32 >> length;
                codes++;
                only = CodeLengthOrder[index];
            }
        }

        if (codes != 1 && space != 0)
        {
            throw Invalid("code length codes that do not fill their space");
        }

        var lengthCode = codes == 1 ? CodeOf([new PrefixCodeWord(0, 0, only)]) : Canonical(codeLengthLengths);
        var lengths = new int[alphabetSize];
        var symbol = 0;
        var previous = 8;
        var repeat = 0;
        var repeatLength = 0;
        space = 32768;
        while (symbol < alphabetSize && space > 0)
        {
            var code = _reader.ReadSymbol(lengthCode);
            if (code < 16)
            {
                lengths[symbol++] = code;
                repeat = 0;
                if (code != 0)
                {
                    previous = code;
                    space -= 32768 >> code;
                }

                continue;
            }

            var extra = code == 16 ? 2 : 3;
            var newLength = code == 16 ? previous : 0;
            if (repeatLength != newLength)
            {
                repeat = 0;
                repeatLength = newLength;
            }

            var before = repeat;
            if (repeat > 0)
            {
                repeat = (repeat - 2) << extra;
            }

            repeat += _reader.ReadBits(extra) + 3;
            var added = repeat - before;
            if (added > alphabetSize - symbol)
            {
                throw Invalid("code lengths repeated past their alphabet");
            }

            lengths.AsSpan(symbol, added).Fill(repeatLength);
            symbol += added;
            if (repeatLength != 0)
            {
                space -= added * (32768 >> repeatLength);
            }
        }

        if (space != 0)
        {
            throw Invalid("code lengths that do not fill their space");
        }

        return Canonical(lengths);
    }

    private int ReadCodeLengthLength()
    {
        var next = _reader.PeekBits(4);
        var (value, length) = (next & 3) switch
        {
            0 => (0, 2),
            1 => (4, 2),
            2 => (3, 2),
            _ => (next & 7) == 3 ? (2, 3) : next == 7 ? (1, 4) : (5, 4),
        };
        _reader.SkipBits(length);
        return value;
    }

    private static PrefixCode Canonical(ReadOnlySpan<int> lengths)
    {
        if (!PrefixCode.TryCanonical(lengths, out var words))
        {
            throw Invalid("code lengths that are not a prefix code");
        }

        return CodeOf(words);
    }

    private static PrefixCode CodeOf(ReadOnlySpan<PrefixCodeWord> words)
    {
        if (!PrefixCode.TryCreate(words, PrefixBitOrder.LowFirst, out var code))
        {
            throw Invalid("codewords that are not a prefix code");
        }

        return code;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private byte[] ReadContextMap(int size, int trees)
    {
        var map = new byte[size];
        if (trees < 2)
        {
            return map;
        }

        var runs = _reader.ReadBits(1) == 1 ? _reader.ReadBits(4) + 1 : 0;
        var code = ReadPrefixCode(trees + runs);
        for (var at = 0; at < size;)
        {
            var symbol = _reader.ReadSymbol(code);
            if (symbol == 0)
            {
                at++;
            }
            else if (symbol <= runs)
            {
                var zeros = (1 << symbol) + _reader.ReadBits(symbol);
                if (zeros > size - at)
                {
                    throw Invalid("a context map run past its end");
                }

                at += zeros;
            }
            else
            {
                map[at++] = (byte)(symbol - runs);
            }
        }

        if (_reader.ReadBits(1) == 1)
        {
            InverseMoveToFront(map);
        }

        return map;
    }

    private static void InverseMoveToFront(Span<byte> values)
    {
        Span<byte> order = stackalloc byte[256];
        for (var index = 0; index < order.Length; index++)
        {
            order[index] = (byte)index;
        }

        for (var at = 0; at < values.Length; at++)
        {
            var index = values[at];
            var value = order[index];
            values[at] = value;
            order[..index].CopyTo(order[1..]);
            order[0] = value;
        }
    }
}
