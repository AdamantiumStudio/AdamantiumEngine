using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>Floor type 1 as the encoder writes it (Vorbis I, 7): posts at even steps of the bark scale, listed coarse
/// to fine so that each is foretold well by the line through the two around it listed before; partitions of three
/// posts of one class, whose pattern book tells which of the three are foretold exactly - those cost nothing more - and
/// a value book the others. A block's floor is the curve its lines' quantization step follows, in steps of table 10.1
/// times two, about 1.09 dB: at each post the least the step may be around it, so the lines between, drawn straight,
/// stay under what each may be; a post within a step of what is foretold takes the foretold, the noise it moves left
/// to the encoder's refitting.</summary>
internal sealed class VorbisFloorEncoder
{
    private const int Multiplier = 2;
    private const int Range = 256 / Multiplier;
    private const int Dimensions = 3;
    private const double DbPerStep = 0.546875;
    private const int Tolerance = 1;
    private const double Foretold = 0.35;

    private readonly int _book;
    private readonly int _patternBook;
    private readonly int _rangeBits;
    private readonly int[] _x;
    private readonly int[] _sorted;
    private readonly int[] _low;
    private readonly int[] _high;
    private readonly int[] _from;
    private readonly int[] _to;
    private readonly int[] _y;
    private readonly int[] _lowest;
    private readonly int[] _highest;
    private readonly bool[] _drawn;
    private readonly int[][] _values;

    /// <param name="lines">The block's lines, a power of two.</param>
    /// <param name="lineWidth">Of a line, in hertz.</param>
    /// <param name="barks">The step between posts.</param>
    /// <param name="book">The book of posts' values: <see cref="ValueBook"/>.</param>
    /// <param name="patternBook">The book of which posts of a partition are foretold: <see cref="PatternBook"/>.</param>
    /// <param name="channels">Each fitted on its own.</param>
    public VorbisFloorEncoder(int lines, double lineWidth, double barks, int book, int patternBook, int channels)
    {
        _book = book;
        _patternBook = patternBook;
        _rangeBits = int.Log2(lines);
        var posts = new SortedSet<int>();
        var top = MaskingBands.BarkOf(lines * lineWidth);
        for (var bark = barks; bark < top; bark += barks)
        {
            var x = (int)Math.Round(MaskingBands.FrequencyOf(bark) / lineWidth);
            if (x > 0 && x < lines)
            {
                posts.Add(x);
            }
        }

        var inner = posts.ToList();
        while (inner.Count % Dimensions != 0 || inner.Count > 63)
        {
            inner.RemoveAt(inner.Count - 1);
        }

        _x = [0, lines, .. CoarseToFine(inner)];
        _sorted = [.. Enumerable.Range(0, _x.Length).OrderBy(index => _x[index])];
        _low = new int[_x.Length];
        _high = new int[_x.Length];
        for (var index = 2; index < _x.Length; index++)
        {
            _low[index] = Neighbor(index, low: true);
            _high[index] = Neighbor(index, low: false);
        }

        // Each post's say: from halfway to the post below to halfway to the one above.
        _from = new int[_x.Length];
        _to = new int[_x.Length];
        for (var at = 0; at < _sorted.Length; at++)
        {
            var x = _x[_sorted[at]];
            _from[_sorted[at]] = at == 0 ? 0 : (_x[_sorted[at - 1]] + x) / 2;
            _to[_sorted[at]] = at == _sorted.Length - 1 ? lines : (_x[_sorted[at + 1]] + x + 1) / 2;
        }

        _y = new int[_x.Length];
        _lowest = new int[_x.Length];
        _highest = new int[_x.Length];
        _drawn = new bool[_x.Length];
        _values = [.. Enumerable.Range(0, channels).Select(_ => new int[_x.Length])];
    }

    /// <summary>The book of a post's value not foretold: small differences likelier, as a smooth curve has them, but
    /// with a long tail - a curve falls off a peak far below the line foretold through it more often than it rises
    /// above, so the odd values, the falls (7.2.4), have more of it. None is zero, as that is told by the pattern.
    /// </summary>
    public static VorbisBook ValueBook() =>
        new(1, [.. Enumerable.Range(0, Range).Select(value =>
        {
            if (value == 0)
            {
                return 1e-4;
            }

            var difference = (value + 1) / 2 - 1;
            var tail = value % 2 == 1 ? 0.13 : 0.02;
            return Math.Exp(-0.3 * difference) + tail * Math.Exp(-0.08 * difference) + 1e-4;
        })]);

    /// <summary>The book of which posts of a partition are foretold, a bit each, the first post lowest.</summary>
    public static VorbisBook PatternBook() =>
        new(1, [.. Enumerable.Range(0, 1 << Dimensions).Select(pattern =>
            Math.Pow(Foretold, Dimensions - int.PopCount(pattern)) * Math.Pow(1 - Foretold, int.PopCount(pattern)))]);

    /// <summary>7.2.2.</summary>
    public void WriteSetup(VorbisBitWriter bits)
    {
        var partitions = (_x.Length - 2) / Dimensions;
        bits.Write((uint)partitions, 5);
        for (var partition = 0; partition < partitions; partition++)
        {
            bits.Write(0, 4);
        }

        // One class: one subclass bit a post, subclass 0 having no book - its post foretold - and 1 the value book.
        bits.Write(Dimensions - 1, 3);
        bits.Write(1, 2);
        bits.Write((uint)_patternBook, 8);
        bits.Write(0, 8);
        bits.Write((uint)_book + 1, 8);
        bits.Write(Multiplier - 1, 2);
        bits.Write((uint)_rangeBits, 4);
        for (var index = 2; index < _x.Length; index++)
        {
            bits.Write((uint)_x[index], _rangeBits);
        }
    }

    /// <summary>The channel's floor of <paramref name="steps"/>, each line's quantization step, drawn into
    /// <paramref name="floor"/> as the decoder will draw it. Where a post's lines round to nothing at its step any
    /// higher floor does as well, so it takes what is foretold if that is high enough.</summary>
    public void Fit(int channel, ReadOnlySpan<float> lines, ReadOnlySpan<float> steps, Span<float> floor)
    {
        var values = _values[channel];
        for (var index = 0; index < _x.Length; index++)
        {
            var least = float.MaxValue;
            var loudest = 0f;
            for (var line = _from[index]; line < _to[index]; line++)
            {
                least = Math.Min(least, steps[line]);
                loudest = Math.Max(loudest, Math.Abs(lines[line]));
            }

            var wanted = Math.Clamp((int)Math.Floor(YOf(least)), 0, Range - 1);
            var silent = Math.Clamp((int)Math.Ceiling(YOf(2 * loudest)), 0, Range - 1);
            _lowest[index] = silent <= wanted ? silent : wanted - Tolerance;
            _highest[index] = silent <= wanted ? Range - 1 : wanted + Tolerance;
            _y[index] = wanted;
        }

        // A silent end takes the step of the post next to it, so the posts between are foretold by a level line.
        _y[0] = _highest[0] == Range - 1 ? Math.Max(_lowest[0], _y[_sorted[1]]) : _y[0];
        _y[1] = _highest[1] == Range - 1 ? Math.Max(_lowest[1], _y[_sorted[^2]]) : _y[1];
        values[0] = _y[0];
        values[1] = _y[1];
        _drawn[0] = _drawn[1] = true;
        for (var index = 2; index < _x.Length; index++)
        {
            _drawn[index] = false;
        }

        for (var index = 2; index < _x.Length; index++)
        {
            var low = _low[index];
            var high = _high[index];
            var predicted = VorbisFloor1.RenderPoint(_x[low], _y[low], _x[high], _y[high], _x[index]);
            _y[index] = Math.Clamp(predicted, Math.Max(_lowest[index], 0), Math.Min(_highest[index], Range - 1));
            values[index] = ValueOf(_y[index], predicted);
            if (values[index] == 0)
            {
                _y[index] = predicted;
            }
            else
            {
                _drawn[low] = _drawn[high] = _drawn[index] = true;
            }
        }

        floor.Fill(1);
        var lx = 0;
        var ly = _y[_sorted[0]] * Multiplier;
        for (var at = 1; at < _sorted.Length; at++)
        {
            var index = _sorted[at];
            if (_drawn[index])
            {
                var hy = _y[index] * Multiplier;
                VorbisFloor1.RenderLine(lx, ly, _x[index], hy, floor);
                lx = _x[index];
                ly = hy;
            }
        }
    }

    /// <summary>7.2.3: the channel's floor as <see cref="Fit"/> made it last.</summary>
    public void Write(VorbisBitWriter bits, VorbisBook book, VorbisBook patternBook, int channel)
    {
        var values = _values[channel];
        var rangeBits = VorbisCodebook.ILog(Range - 1);
        bits.WriteFlag(true);
        bits.Write((uint)values[0], rangeBits);
        bits.Write((uint)values[1], rangeBits);
        for (var first = 2; first < _x.Length; first += Dimensions)
        {
            var pattern = 0;
            for (var post = 0; post < Dimensions; post++)
            {
                pattern |= values[first + post] != 0 ? 1 << post : 0;
            }

            patternBook.Write(bits, pattern);
            for (var post = 0; post < Dimensions; post++)
            {
                if (values[first + post] != 0)
                {
                    book.Write(bits, values[first + post]);
                }
            }
        }
    }

    private static double YOf(float step) => (255 + 20 * Math.Log10(Math.Max(step, 1e-30f)) / DbPerStep) / Multiplier;

    private static int ValueOf(int wanted, int predicted)
    {
        // 7.2.4 read backwards: the value whose final Y is the one wanted.
        var highRoom = Range - predicted;
        var lowRoom = predicted;
        var room = Math.Min(highRoom, lowRoom) * 2;
        var difference = wanted - predicted;
        if (difference == 0)
        {
            return 0;
        }

        var value = difference > 0 ? 2 * difference : -2 * difference - 1;
        if (value < room)
        {
            return value;
        }

        return highRoom > lowRoom ? difference + lowRoom : highRoom - 1 - difference;
    }

    private int Neighbor(int index, bool low)
    {
        var found = -1;
        for (var other = 0; other < index; other++)
        {
            var isSide = low ? _x[other] < _x[index] : _x[other] > _x[index];
            if (isSide && (found < 0 || (low ? _x[other] > _x[found] : _x[other] < _x[found])))
            {
                found = other;
            }
        }

        return found;
    }

    private static List<int> CoarseToFine(List<int> sorted)
    {
        var order = new List<int>();
        var spans = new Queue<int>();
        spans.Enqueue(0);
        spans.Enqueue(sorted.Count);
        while (spans.Count > 0)
        {
            var from = spans.Dequeue();
            var to = spans.Dequeue();
            if (from >= to)
            {
                continue;
            }

            var middle = (from + to) / 2;
            order.Add(sorted[middle]);
            spans.Enqueue(from);
            spans.Enqueue(middle);
            spans.Enqueue(middle + 1);
            spans.Enqueue(to);
        }

        return order;
    }
}
