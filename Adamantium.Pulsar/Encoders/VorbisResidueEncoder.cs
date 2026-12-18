namespace Adamantium.Pulsar.Encoders;

/// <summary>Residue type 2 as the encoder writes it (Vorbis I, 8): the channels' quantized lines interleaved into one
/// vector, cut into partitions, each of the class whose books code it in the fewest bits, of those that hold its values
/// at all. A class's books, by index in <see cref="VorbisResidueBooks.Values"/>, add up over passes, the coarse first:
/// the class of the largest values codes multiples of 289, then of 17, then what is left, so no value is past
/// <see cref="Largest"/>; the class of nothing but zeros codes nothing. Each pass takes from what the passes before
/// left the nearest value its book has.</summary>
internal sealed class VorbisResidueEncoder
{
    private const int Passes = 3;

    private readonly int _end;
    private readonly int _partitionSize;
    private readonly int _firstBook;
    private readonly int[] _classes;
    private readonly int[] _vector = new int[4];
    private readonly int[] _rest;

    /// <param name="end">Of the interleaved vector, where coding ends.</param>
    /// <param name="partitionSize">A multiple of four.</param>
    /// <param name="firstBook">Where the value books begin in the setup, after the class book.</param>
    public VorbisResidueEncoder(int end, int partitionSize, int firstBook)
    {
        _partitionSize = partitionSize;
        _end = end / partitionSize * partitionSize;
        _firstBook = firstBook;
        _classes = new int[_end / partitionSize + 1];
        _rest = new int[partitionSize];
    }

    public static int Classes => VorbisResidueBooks.ClassPasses.Length;

    public static int ClassesPerWord => 2;

    public static int Largest => 8 * 289 + 8 * 17 + 8;

    /// <summary>8.6.1, its class book the one before the value books.</summary>
    public void WriteSetup(VorbisBitWriter bits)
    {
        bits.Write(0, 24);
        bits.Write((uint)_end, 24);
        bits.Write((uint)_partitionSize - 1, 24);
        bits.Write((uint)Classes - 1, 6);
        bits.Write((uint)_firstBook - 1, 8);
        foreach (var books in VorbisResidueBooks.ClassPasses)
        {
            var cascade = 0;
            for (var pass = 0; pass < Passes; pass++)
            {
                cascade |= books[pass] >= 0 ? 1 << pass : 0;
            }

            bits.Write((uint)cascade, 3);
            bits.WriteFlag(false);
        }

        foreach (var books in VorbisResidueBooks.ClassPasses)
        {
            foreach (var book in books)
            {
                if (book >= 0)
                {
                    bits.Write((uint)(_firstBook + book), 8);
                }
            }
        }
    }

    /// <summary>Codes <paramref name="values"/>, the interleaved vector, each within <see cref="Largest"/>.</summary>
    public void Write(VorbisBitWriter bits, VorbisResidueBooks books, ReadOnlySpan<int> values)
    {
        var partitions = Classify(books.Values, values);
        for (var pass = 0; pass < Passes; pass++)
        {
            for (var partition = 0; partition < partitions; partition += ClassesPerWord)
            {
                if (pass == 0)
                {
                    books.Classes.Write(bits, _classes[partition] * Classes + _classes[partition + 1]);
                }

                for (var at = partition; at < Math.Min(partitions, partition + ClassesPerWord); at++)
                {
                    if (VorbisResidueBooks.ClassPasses[_classes[at]][pass] >= 0)
                    {
                        WritePass(bits, books.Values, _classes[at], pass, values.Slice(at * _partitionSize, _partitionSize));
                    }
                }
            }
        }
    }

    private int Classify(VorbisBook[] books, ReadOnlySpan<int> values)
    {
        var partitions = _end / _partitionSize;
        for (var partition = 0; partition < partitions; partition++)
        {
            _classes[partition] = ClassOf(books, values.Slice(partition * _partitionSize, _partitionSize));
        }

        _classes[partitions] = 0;
        return partitions;
    }

    private int ClassOf(VorbisBook[] books, ReadOnlySpan<int> values)
    {
        var any = false;
        foreach (var value in values)
        {
            any |= value != 0;
        }

        if (!any)
        {
            return 0;
        }

        var best = Classes - 1;
        var fewest = int.MaxValue;
        for (var type = 1; type < Classes; type++)
        {
            var cost = BitsOf(books, type, values);
            if (cost < fewest)
            {
                fewest = cost;
                best = type;
            }
        }

        return best;
    }

    private int BitsOf(VorbisBook[] books, int type, ReadOnlySpan<int> values)
    {
        // A class whose last pass leaves anything does not hold the values.
        values.CopyTo(_rest);
        var total = 0;
        for (var pass = 0; pass < Passes && VorbisResidueBooks.ClassPasses[type][pass] >= 0; pass++)
        {
            var book = books[VorbisResidueBooks.ClassPasses[type][pass]];
            var isLast = pass == Passes - 1 || VorbisResidueBooks.ClassPasses[type][pass + 1] < 0;
            for (var at = 0; at < _partitionSize; at += book.Dimensions)
            {
                for (var dimension = 0; dimension < book.Dimensions; dimension++)
                {
                    _vector[dimension] = Take(book, ref _rest[at + dimension]);
                    if (isLast && _rest[at + dimension] != 0)
                    {
                        return int.MaxValue;
                    }
                }

                total += book.BitsOf(book.EntryOf(_vector));
            }
        }

        return total;
    }

    private void WritePass(VorbisBitWriter bits, VorbisBook[] books, int type, int pass, ReadOnlySpan<int> values)
    {
        // The passes before are taken again, each from what the one before left; the pass's own entries are written.
        values.CopyTo(_rest);
        for (var before = 0; before <= pass; before++)
        {
            var index = VorbisResidueBooks.ClassPasses[type][before];
            var book = books[index];
            for (var at = 0; at < _partitionSize; at += book.Dimensions)
            {
                for (var dimension = 0; dimension < book.Dimensions; dimension++)
                {
                    _vector[dimension] = Take(book, ref _rest[at + dimension]);
                }

                if (before == pass)
                {
                    book.Write(bits, book.EntryOf(_vector));
                }
            }
        }
    }

    private static int Take(VorbisBook book, ref int rest)
    {
        var value = Math.Clamp((int)Math.Round((double)rest / book.Step) * book.Step, book.Minimum, book.Largest);
        rest -= value;
        return value;
    }
}
