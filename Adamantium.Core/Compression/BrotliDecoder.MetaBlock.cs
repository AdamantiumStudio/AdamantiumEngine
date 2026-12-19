using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Adamantium.Core.Compression;

/// <summary>A compressed meta-block: its commands, literals, distances and dictionary words (RFC 7932 4, 5, 7, 9.3).</summary>
internal ref partial struct BrotliDecoder
{
    private const int LiteralAlphabet = 256;
    private const int CommandAlphabet = 704;
    private const int LengthMask = (1 << 24) - 1;

    private static readonly ulong[] LengthsOfCommands = CommandLengths();

    private static ReadOnlySpan<int> InsertBase =>
        [0, 1, 2, 3, 4, 5, 6, 8, 10, 14, 18, 26, 34, 50, 66, 98, 130, 194, 322, 578, 1090, 2114, 6210, 22594];

    private static ReadOnlySpan<byte> InsertExtra => [0, 0, 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 7, 8, 9, 10, 12, 14, 24];

    private static ReadOnlySpan<int> CopyBase =>
        [2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 14, 18, 22, 30, 38, 54, 70, 102, 134, 198, 326, 582, 1094, 2118];

    private static ReadOnlySpan<byte> CopyExtra => [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 7, 8, 9, 10, 24];

    private static ReadOnlySpan<byte> InsertCodeBase => [0, 0, 0, 0, 8, 8, 0, 16, 8, 16, 16];

    private static ReadOnlySpan<byte> CopyCodeBase => [0, 8, 0, 8, 0, 8, 16, 0, 16, 8, 16];

    private static ReadOnlySpan<sbyte> ShortDistanceOffsets => [0, 0, 0, 0, -1, 1, -2, 2, -3, 3, -1, 1, -2, 2, -3, 3];

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void DecodeMetaBlock(int length)
    {
        var literals = ReadBlockCategory();
        var commands = ReadBlockCategory();
        var distances = ReadBlockCategory();
        var postfix = _reader.ReadBits(2);
        var direct = _reader.ReadBits(4) << postfix;
        var modes = new byte[literals.Types];
        for (var index = 0; index < modes.Length; index++)
        {
            modes[index] = (byte)_reader.ReadBits(2);
        }

        var literalTrees = ReadCount256();
        var literalMap = ReadContextMap(64 * literals.Types, literalTrees);
        var distanceTrees = ReadCount256();
        var distanceMap = ReadContextMap(4 * distances.Types, distanceTrees);
        var literalCodes = ReadPrefixCodes(literalTrees, LiteralAlphabet);
        var commandCodes = ReadPrefixCodes(commands.Types, CommandAlphabet);
        var distanceCodes = ReadPrefixCodes(distanceTrees, 16 + direct + (48 << postfix));
        _reader.CheckEnd();

        // Every index below is within its array by what is checked as it is read: a context below 64, a tree below the
        // count of trees, a type below the count of types, and output only up to the meta-block's end.
        ref var distanceMapStart = ref MemoryMarshal.GetArrayDataReference(distanceMap);
        ref var literalCodesStart = ref MemoryMarshal.GetArrayDataReference(literalCodes);
        ref var commandCodesStart = ref MemoryMarshal.GetArrayDataReference(commandCodes);
        ref var distanceCodesStart = ref MemoryMarshal.GetArrayDataReference(distanceCodes);
        var output = _output;
        ref var outputStart = ref MemoryMarshal.GetArrayDataReference(output);

        var reader = _reader;
        var written = _written;
        var end = written + length;
        var last = written > 0 ? output[written - 1] : 0;
        var beforeLast = written > 1 ? output[written - 2] : 0;
        var distance0 = _distance0;
        var distance1 = _distance1;
        var distance2 = _distance2;
        var distance3 = _distance3;
        var literalsLeft = literals.Remaining;
        var commandsLeft = commands.Remaining;
        var distancesLeft = distances.Remaining;
        ref var literalRow = ref MemoryMarshal.GetArrayDataReference(literalMap);
        ref var lookup = ref Unsafe.Add(ref MemoryMarshal.GetReference(BrotliContext.Lookup), modes[0] * BrotliContext.ModeSize);
        var isOneTree = IsOneTree(literalMap, 0);
        var distanceRow = 0;
        while (true)
        {
            if (commandsLeft == 0)
            {
                _reader = reader;
                SwitchBlock(ref commands);
                reader = _reader;
                commandsLeft = commands.Remaining;
            }

            commandsLeft--;
            var command = reader.ReadSymbol(in Unsafe.Add(ref commandCodesStart, commands.Type));
            var lengths = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(LengthsOfCommands), command);
            var insertLength = (int)lengths;
            var copyLength = (int)(lengths >> 32);
            var insert = (insertLength & LengthMask) + reader.ReadBits(insertLength >>> 24);
            var copy = (copyLength & LengthMask) + reader.ReadBits(copyLength >>> 24);
            if (insert > end - written)
            {
                reader.CheckEnd();
                throw Invalid("more literals than its meta-block holds");
            }

            var insertEnd = written + insert;
            while (written < insertEnd)
            {
                if (literalsLeft == 0)
                {
                    _reader = reader;
                    SwitchBlock(ref literals);
                    reader = _reader;
                    literalsLeft = literals.Remaining;
                    literalRow = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(literalMap), 64 * literals.Type);
                    lookup = ref Unsafe.Add(ref MemoryMarshal.GetReference(BrotliContext.Lookup),
                        modes[literals.Type] * BrotliContext.ModeSize);
                    isOneTree = IsOneTree(literalMap, literals.Type);
                }

                // The literals up to the end of the insert or of the block, whichever comes first.
                var runEnd = written + Math.Min(literalsLeft, insertEnd - written);
                literalsLeft -= runEnd - written;
                if (isOneTree)
                {
                    reader = ReadLiterals(reader, ref Unsafe.Add(ref outputStart, written), runEnd - written,
                        in Unsafe.Add(ref literalCodesStart, literalRow));
                }
                else
                {
                    reader = ReadLiterals(reader, ref Unsafe.Add(ref outputStart, written), runEnd - written, last,
                        beforeLast, ref lookup, ref literalRow, ref literalCodesStart);
                }

                written = runEnd;
                last = Unsafe.Add(ref outputStart, written - 1);
                beforeLast = written > 1 ? Unsafe.Add(ref outputStart, written - 2) : 0;
            }

            if (written == end)
            {
                break;
            }

            var distanceCode = 0;
            int distance;
            if (command < 128)
            {
                distance = distance0;
            }
            else
            {
                if (distancesLeft == 0)
                {
                    _reader = reader;
                    SwitchBlock(ref distances);
                    reader = _reader;
                    distancesLeft = distances.Remaining;
                    distanceRow = 4 * distances.Type;
                }

                distancesLeft--;
                var tree = Unsafe.Add(ref distanceMapStart, distanceRow + (copy > 4 ? 3 : copy - 2));
                distanceCode = reader.ReadSymbol(in Unsafe.Add(ref distanceCodesStart, tree));
                if (distanceCode < 16)
                {
                    distance = distanceCode switch
                    {
                        0 => distance0,
                        1 => distance1,
                        2 => distance2,
                        3 => distance3,
                        _ => (distanceCode < 10 ? distance0 : distance1) + ShortDistanceOffsets[distanceCode],
                    };
                    if (distance <= 0)
                    {
                        reader.CheckEnd();
                        throw Invalid("a distance of zero or less");
                    }
                }
                else
                {
                    distance = DistanceOf(ref reader, distanceCode, postfix, direct);
                }
            }

            var reach = Math.Min(_windowSize, written);
            if (distance > reach)
            {
                written = WriteDictionaryWord(output, written, end, copy, distance - reach - 1);
                last = written > 0 ? output[written - 1] : 0;
                beforeLast = written > 1 ? output[written - 2] : 0;
            }
            else
            {
                if (distanceCode != 0)
                {
                    distance3 = distance2;
                    distance2 = distance1;
                    distance1 = distance0;
                    distance0 = distance;
                }

                if (copy > end - written)
                {
                    reader.CheckEnd();
                    throw Invalid("a copy longer than its meta-block holds");
                }

                CopyBack(output, written, distance, copy);
                written += copy;
                last = Unsafe.Add(ref outputStart, written - 1);
                beforeLast = Unsafe.Add(ref outputStart, written - 2);
            }

            if (written == end)
            {
                break;
            }
        }

        _reader = reader;
        _written = written;
        _distance0 = distance0;
        _distance1 = distance1;
        _distance2 = distance2;
        _distance3 = distance3;
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static BrotliBitReader ReadLiterals(BrotliBitReader reader, ref byte output, int count, in PrefixCode code)
    {
        for (; count > 0; count--)
        {
            output = (byte)reader.ReadSymbol(in code);
            output = ref Unsafe.Add(ref output, 1);
        }

        return reader;
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static BrotliBitReader ReadLiterals(BrotliBitReader reader, ref byte output, int count, int last, int beforeLast,
        ref byte lookup, ref byte trees, ref PrefixCode codes)
    {
        for (; count > 0; count--)
        {
            var context = Unsafe.Add(ref lookup, last) | Unsafe.Add(ref lookup, 256 + beforeLast);
            beforeLast = last;
            last = reader.ReadSymbol(in Unsafe.Add(ref codes, Unsafe.Add(ref trees, context)));
            output = (byte)last;
            output = ref Unsafe.Add(ref output, 1);
        }

        return reader;
    }

    private static bool IsOneTree(byte[] literalMap, int type)
    {
        var row = literalMap.AsSpan(64 * type, 64);
        return !row.ContainsAnyExcept(row[0]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int DistanceOf(ref BrotliBitReader reader, int code, int postfix, int direct)
    {
        if (code < 16 + direct)
        {
            return code - 15;
        }

        var rest = code - direct - 16;
        var bits = 1 + (rest >> (postfix + 1));
        var high = rest >> postfix;
        var low = rest & ((1 << postfix) - 1);
        var offset = ((2 + (high & 1)) << bits) - 4;
        return ((offset + reader.ReadBits(bits)) << postfix) + low + direct + 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CopyBack(byte[] output, int at, int distance, int length)
    {
        if (distance >= sizeof(ulong) && length <= 2 * sizeof(ulong) && at <= output.Length - 2 * sizeof(ulong))
        {
            // Sixteen bytes, whatever the length: those past it are written over before anything reads them.
            ref var to = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(output), at);
            ref var from = ref Unsafe.Subtract(ref to, distance);
            Unsafe.WriteUnaligned(ref to, Unsafe.ReadUnaligned<ulong>(ref from));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, sizeof(ulong)),
                Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref from, sizeof(ulong))));
            return;
        }

        CopyBackLonger(output, at, distance, length);
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void CopyBackLonger(byte[] output, int at, int distance, int length)
    {
        ref var to = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(output), at);
        ref var from = ref Unsafe.Subtract(ref to, distance);
        if (distance >= sizeof(ulong) && length <= output.Length - at - sizeof(ulong))
        {
            if (length >= 64 && distance >= length)
            {
                Unsafe.CopyBlockUnaligned(ref to, ref from, (uint)length);
                return;
            }

            // Eight bytes at a time, the last up to seven past the copy: they are written over before anything reads them.
            for (var copied = 0; copied < length; copied += sizeof(ulong))
            {
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, copied), Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref from, copied)));
            }

            return;
        }

        if (distance == 1)
        {
            MemoryMarshal.CreateSpan(ref to, length).Fill(from);
            return;
        }

        for (var index = 0; index < length; index++)
        {
            Unsafe.Add(ref to, index) = Unsafe.Add(ref from, index);
        }
    }

    private static int WriteDictionaryWord(byte[] output, int written, int end, int length, int wordId)
    {
        Span<byte> word = stackalloc byte[BrotliTransform.LongestWord];
        var wordLength = BrotliDictionary.Write(length, wordId, word);
        if (wordLength < 0)
        {
            throw Invalid("a dictionary word that does not exist");
        }

        if (wordLength > end - written)
        {
            throw Invalid("a dictionary word longer than its meta-block holds");
        }

        word[..wordLength].CopyTo(output.AsSpan(written));
        return written + wordLength;
    }

    private static ulong[] CommandLengths()
    {
        var lengths = new ulong[CommandAlphabet];
        for (var command = 0; command < CommandAlphabet; command++)
        {
            var insertCode = InsertCodeBase[command >> 6] + ((command >> 3) & 7);
            var copyCode = CopyCodeBase[command >> 6] + (command & 7);
            var insert = (uint)(InsertBase[insertCode] | InsertExtra[insertCode] << 24);
            var copy = (uint)(CopyBase[copyCode] | CopyExtra[copyCode] << 24);
            lengths[command] = insert | (ulong)copy << 32;
        }

        return lengths;
    }
}
