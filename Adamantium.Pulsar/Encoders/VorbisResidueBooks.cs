namespace Adamantium.Pulsar.Encoders;

/// <summary>The books a residue is coded by, and, by class, the value book each pass takes, -1 for none: class 0 takes
/// none. Each value book is a lattice whose values fall off geometrically, each dimension on its own: for -1 to 1 by
/// four values, and -2 to 2, -4 to 4 and -8 to 8 by two, a sparse book, mostly zeros, and a dense one; then coarse
/// books of multiples of 5 and of 9 to 2 steps, of 17 and of 289 to 8, nearly all zeros, which a class takes first for
/// the few large values among small ones. The class book codes two partitions' classes, the first the higher digit, a
/// pair of the same class likelier, as neighbors are. None of it is drawn from any sound.</summary>
internal sealed class VorbisResidueBooks
{
    private static readonly double[] ClassWeights = [3, 2, 1.5, 2, 1.5, 2, 1.5, 1, 1, 0.5, 0.5, 0.2, 0.05];

    public VorbisResidueBooks()
    {
        Values =
        [
            Geometric(4, 1, 1, 0.09),
            Geometric(4, 1, 1, 0.35),
            Geometric(2, 2, 1, 0.3),
            Geometric(2, 2, 1, 0.65),
            Geometric(2, 4, 1, 0.4),
            Geometric(2, 4, 1, 0.75),
            Geometric(2, 8, 1, 0.55),
            Geometric(2, 8, 1, 0.85),
            Geometric(2, 2, 5, 0.1),
            Geometric(2, 2, 9, 0.1),
            Geometric(2, 8, 17, 0.15),
            Geometric(2, 8, 289, 0.15),
        ];

        var count = ClassPasses.Length;
        var weights = new double[count * count];
        for (var first = 0; first < count; first++)
        {
            for (var second = 0; second < count; second++)
            {
                weights[first * count + second] = ClassWeights[first] * ClassWeights[second] * (first == second ? 3 : 1);
            }
        }

        Classes = new VorbisBook(2, weights);
    }

    public static int[][] ClassPasses { get; } =
    [
        [-1, -1, -1], [0, -1, -1], [1, -1, -1], [2, -1, -1], [3, -1, -1], [4, -1, -1], [5, -1, -1], [6, -1, -1],
        [7, -1, -1], [8, 2, -1], [9, 4, -1], [10, 6, -1], [11, 10, 7],
    ];

    public VorbisBook Classes { get; }

    public VorbisBook[] Values { get; }

    private static VorbisBook Geometric(int dimensions, int steps, int step, double falloff) =>
        VorbisBook.Lattice(dimensions, 2 * steps + 1, -steps * step, step,
            value => Math.Pow(falloff, Math.Abs(value) / (double)step));
}
