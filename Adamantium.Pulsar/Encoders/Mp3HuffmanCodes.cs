namespace Adamantium.Pulsar.Encoders;

/// <summary>The Huffman codes of Layer III, table 3-B.7, the way a coder writes them: the bits each table spends on the
/// values of a region, the cheapest table for them, and the codes themselves.</summary>
internal static class Mp3HuffmanCodes
{
    /// <summary>The largest value table 15 holds before the escape tables take over.</summary>
    public const int LargestSmall = 15;

    /// <summary>The largest value Layer III holds: the escape and 13 linbits.</summary>
    public const int Largest = Escape + (1 << 13) - 1;

    private const int Quadruples = 32;
    private const int Escape = 15;

    private static readonly int[] Linbits = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 6, 8, 10, 13, 4, 5, 6, 7, 8, 9, 11, 13];
    private static readonly int[] SmallTables = [1, 2, 3, 5, 6, 7, 8, 9, 10, 11, 12, 13, 15];
    private static readonly uint[][] Codes = new uint[Quadruples + 1][];
    private static readonly byte[][] Lengths = new byte[Quadruples + 1][];
    private static readonly int[] Sizes = new int[Quadruples + 1];

    /// <summary>Every table of pairs there is, 0, 4 and 14 not.</summary>
    public static readonly int[] Tables = [.. SmallTables, .. Enumerable.Range(16, 16)];

    static Mp3HuffmanCodes() => ReadCodes();

    public static int LinbitsOf(int table) => Linbits[table];

    /// <summary>The largest value the table holds.</summary>
    public static int LargestOf(int table) => table >= 16 ? Escape + (1 << Linbits[table]) - 1 : Sizes[table] - 1;

    /// <summary>The table spending the fewest bits on the values from <paramref name="from"/> to <paramref name="to"/>,
    /// pairs whose largest is <paramref name="largest"/>; table 0 where all are 0. The signs are not counted.</summary>
    public static int BestTable(ReadOnlySpan<int> values, int from, int to, int largest, out int bits)
    {
        bits = 0;
        if (largest == 0)
        {
            return 0;
        }

        var best = 0;
        bits = int.MaxValue;
        if (largest <= LargestSmall)
        {
            foreach (var table in SmallTables)
            {
                if (Sizes[table] > largest)
                {
                    var spent = BitsOf(values, from, to, table, bits);
                    if (spent < bits)
                    {
                        bits = spent;
                        best = table;
                    }
                }
            }

            return best;
        }

        for (var first = 16; first <= 24; first += 8)
        {
            var table = first;
            while (Escape + (1 << Linbits[table]) - 1 < largest)
            {
                table++;
            }

            var spent = BitsOf(values, from, to, table, bits);
            if (spent < bits)
            {
                bits = spent;
                best = table;
            }
        }

        return best;
    }

    /// <summary>What the pairs from <paramref name="from"/> to <paramref name="to"/> spend in the table, its linbits with
    /// them; past <paramref name="limit"/> the counting stops.</summary>
    public static int BitsOf(ReadOnlySpan<int> values, int from, int to, int table, int limit = int.MaxValue)
    {
        var lengths = Lengths[CodesOf(table)];
        var linbits = Linbits[table];
        var bits = 0;
        for (var at = from; at < to && bits < limit; at += 2)
        {
            var x = values[at];
            var y = values[at + 1];
            if (linbits > 0)
            {
                bits += x >= Escape ? linbits : 0;
                bits += y >= Escape ? linbits : 0;
                x = Math.Min(x, Escape);
                y = Math.Min(y, Escape);
            }

            bits += lengths[x * 16 + y];
        }

        return bits;
    }

    /// <summary>What the quadruples from <paramref name="from"/> to <paramref name="to"/> spend in table A and in table
    /// B, the signs not counted.</summary>
    public static void QuadrupleBitsOf(ReadOnlySpan<int> values, int from, int to, out int bitsA, out int bitsB)
    {
        var lengths = Lengths[Quadruples];
        bitsA = 0;
        for (var at = from; at < to; at += 4)
        {
            bitsA += lengths[QuadrupleOf(values, at)];
        }

        bitsB = to - from;
    }

    /// <summary>The pairs from <paramref name="from"/> to <paramref name="to"/> in the table, each value's linbits and
    /// sign after its code's.</summary>
    public static void WritePairs(Mp3BitWriter writer, ReadOnlySpan<int> values, ReadOnlySpan<float> lines, int from,
        int to, int table)
    {
        if (table == 0)
        {
            return;
        }

        var codes = Codes[CodesOf(table)];
        var lengths = Lengths[CodesOf(table)];
        var linbits = Linbits[table];
        for (var at = from; at < to; at += 2)
        {
            var x = values[at];
            var y = values[at + 1];
            var codeX = linbits > 0 ? Math.Min(x, Escape) : x;
            var codeY = linbits > 0 ? Math.Min(y, Escape) : y;
            writer.Write(codes[codeX * 16 + codeY], lengths[codeX * 16 + codeY]);
            WriteValue(writer, x, lines[at], linbits);
            WriteValue(writer, y, lines[at + 1], linbits);
        }
    }

    public static void WriteQuadruples(Mp3BitWriter writer, ReadOnlySpan<int> values, ReadOnlySpan<float> lines, int from,
        int to, bool tableB)
    {
        var codes = Codes[Quadruples];
        var lengths = Lengths[Quadruples];
        for (var at = from; at < to; at += 4)
        {
            var quadruple = QuadrupleOf(values, at);
            if (tableB)
            {
                writer.Write(15 - quadruple, 4);
            }
            else
            {
                writer.Write(codes[quadruple], lengths[quadruple]);
            }

            for (var one = 0; one < 4; one++)
            {
                if (values[at + one] != 0)
                {
                    writer.WriteBit(lines[at + one] < 0);
                }
            }
        }
    }

    private static void WriteValue(Mp3BitWriter writer, int value, float line, int linbits)
    {
        if (linbits > 0 && value >= Escape)
        {
            writer.Write(value - Escape, linbits);
        }

        if (value != 0)
        {
            writer.WriteBit(line < 0);
        }
    }

    private static int QuadrupleOf(ReadOnlySpan<int> values, int at) =>
        values[at] << 3 | values[at + 1] << 2 | values[at + 2] << 1 | values[at + 3];

    private static int CodesOf(int table) => table >= 24 ? 24 : table >= 16 ? 16 : table;

    private static void ReadCodes()
    {
        using var resource = typeof(Mp3HuffmanCodes).Assembly.GetManifestResourceStream("Mp3Huffman.txt");
        using var reader = new StreamReader(resource);
        var table = 0;
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts[0].StartsWith('#'))
            {
                continue;
            }

            if (parts[0] == "table")
            {
                table = int.Parse(parts[1]);
                Codes[table] = new uint[256];
                Lengths[table] = new byte[256];
                continue;
            }

            var value = 0;
            for (var part = 0; part < parts.Length - 1; part++)
            {
                value = value << (parts.Length == 5 ? 1 : 4) | int.Parse(parts[part]);
            }

            var code = parts[^1];
            Codes[table][value] = Convert.ToUInt32(code, 2);
            Lengths[table][value] = (byte)code.Length;
            Sizes[table] = Math.Max(Sizes[table], (value >> 4) + 1);
        }
    }
}
