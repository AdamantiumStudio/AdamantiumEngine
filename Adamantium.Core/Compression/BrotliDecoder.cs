using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Adamantium.Core.Compression;

/// <summary>One Brotli stream being decoded: its bits, its headers and prefix codes (RFC 7932 3, 9).</summary>
internal ref partial struct BrotliDecoder
{
    private const int BlockCountAlphabet = 26;
    private const int CodeLengthAlphabet = 18;

    private readonly ReadOnlySpan<byte> _input;
    private readonly int _maximumLength;
    private ulong _bits;
    private int _bitCount;
    private int _position;
    private byte[] _output;
    private int _written;
    private int _windowSize;
    private int _distance0;
    private int _distance1;
    private int _distance2;
    private int _distance3;

    public BrotliDecoder(ReadOnlySpan<byte> input, int maximumLength)
    {
        _input = input;
        _maximumLength = Math.Min(maximumLength, Array.MaxLength);
        _output = new byte[Math.Min(Math.Max(input.Length * 4L, 256), _maximumLength)];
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
            var isLast = ReadBits(1) == 1;
            if (isLast && ReadBits(1) == 1)
            {
                break;
            }

            var nibbles = ReadBits(2);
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
            Reserve(length);
            if (!isLast && ReadBits(1) == 1)
            {
                Align();
                ReadBytes(_output.AsSpan(_written, length));
                _written += length;
                continue;
            }

            DecodeMetaBlock(length);
            if (isLast)
            {
                break;
            }
        }

        Align();
        if (_bitCount != 0 || _position != _input.Length)
        {
            throw Invalid("data after the end of the stream");
        }

        return _output.AsSpan(0, _written).ToArray();
    }

    private int ReadWindowBits()
    {
        if (ReadBits(1) == 0)
        {
            return 16;
        }

        var bits = ReadBits(3);
        if (bits != 0)
        {
            return 17 + bits;
        }

        bits = ReadBits(3);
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
            var nibble = ReadBits(4);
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
        if (ReadBits(1) != 0)
        {
            throw Invalid("a reserved bit set");
        }

        var bytes = ReadBits(2);
        var length = 0;
        for (var index = 0; index < bytes; index++)
        {
            var value = ReadBits(8);
            if (index == bytes - 1 && bytes > 1 && value == 0)
            {
                throw Invalid("a metadata length with a needless last byte");
            }

            length |= value << (8 * index);
        }

        Align();
        SkipBytes(bytes > 0 ? length + 1 : 0);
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
            Array.Resize(ref _output, (int)Math.Min(size, _maximumLength));
        }
    }

    private int ReadCount256()
    {
        if (ReadBits(1) == 0)
        {
            return 1;
        }

        var bits = ReadBits(3);
        return bits == 0 ? 2 : (1 << bits) + 1 + ReadBits(bits);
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
        var symbol = ReadSymbol(category.TypeCode);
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

    private int ReadBlockCount(PrefixCode code)
    {
        var symbol = ReadSymbol(code);
        return BlockCountBase[symbol] + ReadBits(BlockCountExtra[symbol]);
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
        var skip = ReadBits(2);
        return skip == 1 ? ReadSimplePrefixCode(alphabetSize) : ReadComplexPrefixCode(alphabetSize, skip);
    }

    private PrefixCode ReadSimplePrefixCode(int alphabetSize)
    {
        var bits = 0;
        while (1 << bits < alphabetSize)
        {
            bits++;
        }

        var count = ReadBits(2) + 1;
        Span<int> symbols = stackalloc int[4];
        for (var index = 0; index < count; index++)
        {
            symbols[index] = ReadBits(bits);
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
            _ => ReadBits(1) == 0 ? [2, 2, 2, 2] : [1, 2, 3, 3],
        };
        var lengths = new int[alphabetSize];
        for (var index = 0; index < count; index++)
        {
            lengths[symbols[index]] = listed[index];
        }

        return Canonical(lengths);
    }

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
            var code = ReadSymbol(lengthCode);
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

            repeat += ReadBits(extra) + 3;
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
        if (_bitCount < 4)
        {
            Fill();
        }

        var next = (int)(_bits & 15);
        var (value, length) = (next & 3) switch
        {
            0 => (0, 2),
            1 => (4, 2),
            2 => (3, 2),
            _ => (next & 7) == 3 ? (2, 3) : next == 7 ? (1, 4) : (5, 4),
        };
        Drop(length);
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

    private byte[] ReadContextMap(int size, int trees)
    {
        var map = new byte[size];
        if (trees < 2)
        {
            return map;
        }

        var runs = ReadBits(1) == 1 ? ReadBits(4) + 1 : 0;
        var code = ReadPrefixCode(trees + runs);
        for (var at = 0; at < size;)
        {
            var symbol = ReadSymbol(code);
            if (symbol == 0)
            {
                at++;
            }
            else if (symbol <= runs)
            {
                var zeros = (1 << symbol) + ReadBits(symbol);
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

        if (ReadBits(1) == 1)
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Fill()
    {
        while (_bitCount <= 56 && _position < _input.Length)
        {
            _bits |= (ulong)_input[_position++] << _bitCount;
            _bitCount += 8;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Drop(int count)
    {
        if (count > _bitCount)
        {
            throw Invalid("data that ends early");
        }

        _bits >>= count;
        _bitCount -= count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ReadBits(int count)
    {
        if (_bitCount < count)
        {
            Fill();
        }

        var value = (int)(_bits & ((1UL << count) - 1));
        Drop(count);
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ReadSymbol(in PrefixCode code)
    {
        if (_bitCount < 15)
        {
            Fill();
        }

        var symbol = code.Decode(_bits, out var length);
        if (symbol < 0)
        {
            throw Invalid("bits that begin no codeword");
        }

        Drop(length);
        return symbol;
    }

    private void Align()
    {
        if (ReadBits(_bitCount & 7) != 0)
        {
            throw Invalid("fill bits that are not zero");
        }
    }

    private void ReadBytes(Span<byte> destination)
    {
        var at = 0;
        for (; at < destination.Length && _bitCount >= 8; at++)
        {
            destination[at] = (byte)_bits;
            _bits >>= 8;
            _bitCount -= 8;
        }

        var rest = destination.Length - at;
        if (rest > _input.Length - _position)
        {
            throw Invalid("data that ends early");
        }

        _input.Slice(_position, rest).CopyTo(destination[at..]);
        _position += rest;
    }

    private void SkipBytes(int count)
    {
        for (; count > 0 && _bitCount >= 8; count--)
        {
            _bits >>= 8;
            _bitCount -= 8;
        }

        if (count > _input.Length - _position)
        {
            throw Invalid("data that ends early");
        }

        _position += count;
    }

    private static InvalidDataException Invalid(string what) => new($"The Brotli data is not valid: {what}.");
}
