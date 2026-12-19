using System;

namespace Adamantium.Core.Compression;

/// <summary>A compressed meta-block: its commands, literals, distances and dictionary words (RFC 7932 4, 5, 7, 9.3).</summary>
internal ref partial struct BrotliDecoder
{
    private const int LiteralAlphabet = 256;
    private const int CommandAlphabet = 704;

    private static ReadOnlySpan<int> InsertBase =>
        [0, 1, 2, 3, 4, 5, 6, 8, 10, 14, 18, 26, 34, 50, 66, 98, 130, 194, 322, 578, 1090, 2114, 6210, 22594];

    private static ReadOnlySpan<byte> InsertExtra => [0, 0, 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 7, 8, 9, 10, 12, 14, 24];

    private static ReadOnlySpan<int> CopyBase =>
        [2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 14, 18, 22, 30, 38, 54, 70, 102, 134, 198, 326, 582, 1094, 2118];

    private static ReadOnlySpan<byte> CopyExtra => [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 7, 8, 9, 10, 24];

    private static ReadOnlySpan<byte> InsertCodeBase => [0, 0, 0, 0, 8, 8, 0, 16, 8, 16, 16];

    private static ReadOnlySpan<byte> CopyCodeBase => [0, 8, 0, 8, 0, 8, 16, 0, 16, 8, 16];

    private static ReadOnlySpan<sbyte> ShortDistanceOffsets => [0, 0, 0, 0, -1, 1, -2, 2, -3, 3, -1, 1, -2, 2, -3, 3];

    private void DecodeMetaBlock(int length)
    {
        var literals = ReadBlockCategory();
        var commands = ReadBlockCategory();
        var distances = ReadBlockCategory();
        var postfix = ReadBits(2);
        var direct = ReadBits(4) << postfix;
        var modes = new byte[literals.Types];
        for (var index = 0; index < modes.Length; index++)
        {
            modes[index] = (byte)ReadBits(2);
        }

        var literalTrees = ReadCount256();
        var literalMap = ReadContextMap(64 * literals.Types, literalTrees);
        var distanceTrees = ReadCount256();
        var distanceMap = ReadContextMap(4 * distances.Types, distanceTrees);
        var literalCodes = ReadPrefixCodes(literalTrees, LiteralAlphabet);
        var commandCodes = ReadPrefixCodes(commands.Types, CommandAlphabet);
        var distanceCodes = ReadPrefixCodes(distanceTrees, 16 + direct + (48 << postfix));

        var end = _written + length;
        var literalMapAt = 0;
        var mode = modes[0];
        var distanceMapAt = 0;
        while (true)
        {
            if (commands.Remaining == 0)
            {
                SwitchBlock(ref commands);
            }

            commands.Remaining--;
            var command = ReadSymbol(commandCodes[commands.Type]);
            var range = command >> 6;
            var insertCode = InsertCodeBase[range] + ((command >> 3) & 7);
            var copyCode = CopyCodeBase[range] + (command & 7);
            var insert = InsertBase[insertCode] + ReadBits(InsertExtra[insertCode]);
            var copy = CopyBase[copyCode] + ReadBits(CopyExtra[copyCode]);
            if (insert > end - _written)
            {
                throw Invalid("more literals than its meta-block holds");
            }

            for (var index = 0; index < insert; index++)
            {
                if (literals.Remaining == 0)
                {
                    SwitchBlock(ref literals);
                    literalMapAt = 64 * literals.Type;
                    mode = modes[literals.Type];
                }

                literals.Remaining--;
                var last = _written > 0 ? _output[_written - 1] : 0;
                var beforeLast = _written > 1 ? _output[_written - 2] : 0;
                var tree = literalMap[literalMapAt + BrotliContext.Of(mode, last, beforeLast)];
                _output[_written++] = (byte)ReadSymbol(literalCodes[tree]);
            }

            if (_written == end)
            {
                break;
            }

            var distanceCode = 0;
            int distance;
            if (command < 128)
            {
                distance = _distance0;
            }
            else
            {
                if (distances.Remaining == 0)
                {
                    SwitchBlock(ref distances);
                    distanceMapAt = 4 * distances.Type;
                }

                distances.Remaining--;
                var tree = distanceMap[distanceMapAt + (copy > 4 ? 3 : copy - 2)];
                distanceCode = ReadSymbol(distanceCodes[tree]);
                distance = DistanceOf(distanceCode, postfix, direct);
            }

            var reach = Math.Min(_windowSize, _written);
            if (distance > reach)
            {
                WriteDictionaryWord(copy, distance - reach - 1, end);
            }
            else
            {
                if (distanceCode != 0)
                {
                    _distance3 = _distance2;
                    _distance2 = _distance1;
                    _distance1 = _distance0;
                    _distance0 = distance;
                }

                CopyBack(distance, copy, end);
            }

            if (_written == end)
            {
                break;
            }
        }
    }

    private int DistanceOf(int code, int postfix, int direct)
    {
        if (code < 16)
        {
            var distance = code switch
            {
                0 => _distance0,
                1 => _distance1,
                2 => _distance2,
                3 => _distance3,
                _ => (code < 10 ? _distance0 : _distance1) + ShortDistanceOffsets[code],
            };
            if (distance <= 0)
            {
                throw Invalid("a distance of zero or less");
            }

            return distance;
        }

        if (code < 16 + direct)
        {
            return code - 15;
        }

        var rest = code - direct - 16;
        var bits = 1 + (rest >> (postfix + 1));
        var high = rest >> postfix;
        var low = rest & ((1 << postfix) - 1);
        var offset = ((2 + (high & 1)) << bits) - 4;
        return ((offset + ReadBits(bits)) << postfix) + low + direct + 1;
    }

    private void CopyBack(int distance, int length, int end)
    {
        if (length > end - _written)
        {
            throw Invalid("a copy longer than its meta-block holds");
        }

        var from = _written - distance;
        if (distance >= length)
        {
            _output.AsSpan(from, length).CopyTo(_output.AsSpan(_written));
        }
        else
        {
            for (var index = 0; index < length; index++)
            {
                _output[_written + index] = _output[from + index];
            }
        }

        _written += length;
    }

    private void WriteDictionaryWord(int length, int wordId, int end)
    {
        Span<byte> word = stackalloc byte[BrotliTransform.LongestWord];
        var written = BrotliDictionary.Write(length, wordId, word);
        if (written < 0)
        {
            throw Invalid("a dictionary word that does not exist");
        }

        if (written > end - _written)
        {
            throw Invalid("a dictionary word longer than its meta-block holds");
        }

        word[..written].CopyTo(_output.AsSpan(_written));
        _written += written;
    }
}
