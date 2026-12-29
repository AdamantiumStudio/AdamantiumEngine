using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>A codebook the encoder makes (Vorbis I, 3): its codeword lengths by Huffman's construction from how likely
/// each entry is, no longer than 24 bits as the least likely are made likelier, the codewords as the specification gives
/// them out. A book of vectors has a lattice each dimension shares (lookup 1): <see cref="Values"/> values from
/// <see cref="Minimum"/> by <see cref="Step"/> up to <see cref="Largest"/>, an entry's first dimension the lowest
/// digit, its whole numbers packed as float32_pack has them; a scalar book has none.</summary>
internal sealed class VorbisBook
{
    private const int Longest = 24;

    private readonly int[] _lengths;
    private readonly uint[] _reversed;

    /// <summary>A book whose entries are as likely as <paramref name="weights"/> say.</summary>
    public VorbisBook(int dimensions, double[] weights, int values = 0, int minimum = 0, int step = 0)
    {
        Dimensions = dimensions;
        Entries = weights.Length;
        Values = values;
        Minimum = minimum;
        Step = step;
        _lengths = LengthsOf(weights);
        _reversed = new uint[Entries];
        if (Entries == 1)
        {
            return;
        }

        if (!VorbisCodebook.TryAssign(_lengths, out var words))
        {
            throw new InvalidOperationException("The codeword lengths make no code.");
        }

        foreach (var word in words)
        {
            // Read from its first bit, which the code has highest; written the lowest first.
            var reversed = 0u;
            for (var bit = 0; bit < word.Length; bit++)
            {
                reversed |= (word.Code >> bit & 1) << (word.Length - 1 - bit);
            }

            _reversed[word.Symbol] = reversed;
        }
    }

    public int Dimensions { get; }

    public int Entries { get; }

    public int Values { get; }

    public int Minimum { get; }

    public int Step { get; }

    public int Largest => Minimum + (Values - 1) * Step;

    /// <summary>A lattice book of every vector of <paramref name="values"/> values, each as likely as its dimensions'
    /// <paramref name="weightOf"/> together.</summary>
    public static VorbisBook Lattice(int dimensions, int values, int minimum, int step, Func<int, double> weightOf)
    {
        var entries = 1;
        for (var dimension = 0; dimension < dimensions; dimension++)
        {
            entries *= values;
        }

        var weights = new double[entries];
        for (var entry = 0; entry < entries; entry++)
        {
            var weight = 1.0;
            for (int dimension = 0, rest = entry; dimension < dimensions; dimension++, rest /= values)
            {
                weight *= weightOf(minimum + rest % values * step);
            }

            weights[entry] = weight;
        }

        return new VorbisBook(dimensions, weights, values, minimum, step);
    }

    public int BitsOf(int entry) => _lengths[entry];

    public void Write(VorbisBitWriter bits, int entry) => bits.Write(_reversed[entry], _lengths[entry]);

    /// <summary>Of the lattice, the entry of a vector of its values.</summary>
    public int EntryOf(ReadOnlySpan<int> vector)
    {
        var entry = 0;
        for (var dimension = Dimensions - 1; dimension >= 0; dimension--)
        {
            entry = entry * Values + (vector[dimension] - Minimum) / Step;
        }

        return entry;
    }

    /// <summary>3.2.1: the sync pattern, its shape, each entry's length, and the lattice where it has one.</summary>
    public void WriteSetup(VorbisBitWriter bits)
    {
        bits.Write(0x564342, 24);
        bits.Write((uint)Dimensions, 16);
        bits.Write((uint)Entries, 24);
        bits.WriteFlag(false);
        bits.WriteFlag(false);
        foreach (var length in _lengths)
        {
            bits.Write((uint)length - 1, 5);
        }

        if (Values == 0)
        {
            bits.Write(0, 4);
            return;
        }

        var valueBits = Math.Max(1, VorbisCodebook.ILog(Values - 1));
        bits.Write(1, 4);
        bits.Write(Pack(Minimum), 32);
        bits.Write(Pack(Step), 32);
        bits.Write((uint)valueBits - 1, 4);
        bits.WriteFlag(false);
        for (var value = 0; value < Values; value++)
        {
            bits.Write((uint)value, valueBits);
        }
    }

    private static uint Pack(int value) =>
        value == 0 ? 0 : (value < 0 ? 0x80000000u : 0) | 788u << 21 | (uint)Math.Abs(value);

    private static int[] LengthsOf(double[] weights)
    {
        var lengths = new int[weights.Length];
        if (weights.Length == 1)
        {
            lengths[0] = 1;
            return lengths;
        }

        var total = weights.Sum();
        var floor = 0.0;
        while (true)
        {
            // The two least likely joined until one is left; each entry's depth is its length.
            var parent = new int[2 * weights.Length - 1];
            var queue = new PriorityQueue<int, double>();
            for (var entry = 0; entry < weights.Length; entry++)
            {
                queue.Enqueue(entry, weights[entry] + floor);
            }

            var next = weights.Length;
            while (queue.Count > 1)
            {
                queue.TryDequeue(out var first, out var firstWeight);
                queue.TryDequeue(out var second, out var secondWeight);
                parent[first] = parent[second] = next;
                queue.Enqueue(next++, firstWeight + secondWeight);
            }

            var root = next - 1;
            var deepest = 0;
            for (var entry = 0; entry < weights.Length; entry++)
            {
                var depth = 0;
                for (var node = entry; node != root; node = parent[node])
                {
                    depth++;
                }

                lengths[entry] = depth;
                deepest = Math.Max(deepest, depth);
            }

            if (deepest <= Longest)
            {
                return lengths;
            }

            floor = floor == 0 ? total * 1e-7 : floor * 4;
        }
    }
}
