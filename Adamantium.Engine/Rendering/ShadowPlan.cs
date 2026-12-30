using System;
using Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.Rendering;

// What a quality of a directional light's shadows by maps is made of.
internal sealed class ShadowPlan
{
    /// <summary>The most squares there are.</summary>
    public const int MostSquares = 4;

    private static readonly double[] Far = [22, 80, 260, 900];

    private static readonly ShadowPlan Low = new(1024, [18, 60, 200], [1, 2, 4], [0, 0, 1]) { IsPlain = true };
    private static readonly ShadowPlan Medium = new(1024, Far, [1, 2, 4, 8], [0, 0, 1, 3]);
    private static readonly ShadowPlan High = new(1536, Far, [1, 2, 4, 8], [0, 0, 1, 3]);
    private static readonly ShadowPlan Highest = new(2560, Far, [1, 1, 2, 4], [0, 0, 0, 1]);

    private ShadowPlan(uint side, double[] ends, int[] turns, int[] moments)
    {
        Side = side;
        Ends = ends;
        Turns = turns;
        Moments = moments;
    }

    /// <summary>How many texels a side the squares have.</summary>
    public uint Side { get; }

    /// <summary>Up to how far from the eye each square goes: the first two over what is in view, the others all round.
    /// </summary>
    public double[] Ends { get; }

    /// <summary>Every how many frames a square is drawn anew.</summary>
    public int[] Turns { get; }

    /// <summary>At which of those frames: no two of the wider ones in one.</summary>
    public int[] Moments { get; }

    /// <summary>Whether a shadow is read between four texels alone, its edge as hard as they are.</summary>
    public bool IsPlain { get; private init; }

    /// <summary>What <paramref name="quality"/> is made of; null for no shadows.</summary>
    public static ShadowPlan Of(ShadowQuality quality) => quality switch
    {
        ShadowQuality.Off => null,
        ShadowQuality.Low => Low,
        ShadowQuality.Medium => Medium,
        ShadowQuality.High => High,
        ShadowQuality.Highest => Highest,
        _ => throw new ArgumentOutOfRangeException(nameof(quality), quality, null)
    };

    /// <summary>The squares, none of them placed.</summary>
    public ShadowView[] MakeViews()
    {
        var views = new ShadowView[Ends.Length];
        for (var i = 0; i < views.Length; i++)
        {
            views[i] = new ShadowView(i, Side);
        }

        return views;
    }
}
