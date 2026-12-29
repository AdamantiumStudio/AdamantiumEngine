using System;
using System.Collections.Generic;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.VisualEffects;

/// <summary>Grows a lightning channel: a line halved again and again, each middle pushed aside at random, with branches
/// splitting off it the same way.</summary>
internal sealed class LightningChannel(Random random)
{
    private const int MainTurns = 6;
    private const int BranchTurns = 5;
    private const int DeepestBranch = 2;

    private readonly List<Vector3F> points = [];
    private readonly List<Vector3F> halved = [];

    /// <summary>Adds to <paramref name="segments"/> a channel from the origin to the settings' target, with branches.
    /// </summary>
    public void Grow(ILightningSettings settings, List<LightningSegment> segments)
    {
        var length = settings.Target.Length();
        if (!float.IsFinite(length) || length < 1e-3f)
        {
            return;
        }

        GrowBranch(settings, Vector3F.Zero, settings.Target, 0, 0f, length, segments);
    }

    private void GrowBranch(ILightningSettings settings, Vector3F from, Vector3F to, int depth, float reachedFrom,
        float mainLength, List<LightningSegment> segments)
    {
        var path = Zigzag(from, to, depth == 0 ? MainTurns : BranchTurns, settings.Jaggedness);
        var thickness = Math.Max(settings.Thickness, 1e-4f) * MathF.Pow(0.55f, depth);
        var brightness = MathF.Pow(0.45f, depth);
        var reached = reachedFrom;
        var start = segments.Count;
        for (var i = 1; i < path.Length; i++)
        {
            var next = reached + (path[i] - path[i - 1]).Length() / mainLength;
            segments.Add(LightningSegment.Between(path[i - 1], path[i], thickness, brightness, reached, next));
            reached = next;
        }

        if (depth >= DeepestBranch)
        {
            return;
        }

        // Branches split off along the way, fewer and shorter the deeper they are, slanting off the way they leave.
        var chance = Math.Clamp(settings.Branching, 0f, 1f) * (depth == 0 ? 0.14f : 0.07f);
        var whole = (to - from).Length();
        for (var i = 2; i < path.Length - 2; i++)
        {
            if (random.NextSingle() >= chance)
            {
                continue;
            }

            // Leaning the way the strike goes, so branches reach on toward the ground rather than sideways.
            var onward = Vector3F.Normalize(to - from);
            var leaning = Vector3F.Normalize(path[i + 1] - path[i]) + onward;
            var way = leaning.Length() > 1e-3f ? Vector3F.Normalize(leaning) : onward;
            var slant = 0.35f + random.NextSingle() * 0.5f;
            var aside = PickAside(way);
            var heading = Vector3F.Normalize(way * MathF.Cos(slant) + aside * MathF.Sin(slant));
            if (Vector3F.Dot(heading, onward) < 0.3f)
            {
                // Never back up the way it came: turned to the other side of the channel instead.
                heading = Vector3F.Normalize(way * MathF.Cos(slant) - aside * MathF.Sin(slant) + onward * 0.5f);
            }
            var left = 1f - (float)i / (path.Length - 1);
            var reach = whole * left * (0.25f + random.NextSingle() * 0.45f);
            GrowBranch(settings, path[i], path[i] + heading * reach, depth + 1,
                segments[start + i - 1].Arrival.Y, mainLength, segments);
        }
    }

    // The line from one end to the other halved the given number of times, each middle pushed aside by the jaggedness.
    private Vector3F[] Zigzag(Vector3F from, Vector3F to, int turns, float jaggedness)
    {
        points.Clear();
        points.Add(from);
        points.Add(to);
        for (var turn = 0; turn < turns; turn++)
        {
            halved.Clear();
            for (var i = 0; i < points.Count - 1; i++)
            {
                var start = points[i];
                var end = points[i + 1];
                var span = (end - start).Length();
                // The finer the turn, the less it strays: wide bends with small kinks, not fuzz.
                var finer = 1f - 0.6f * turn / Math.Max(turns - 1, 1);
                var push = span * Math.Clamp(jaggedness, 0f, 1f) * finer * (0.4f + random.NextSingle() * 0.6f);
                var middle = (start + end) * 0.5f;
                halved.Add(start);
                // Two ends that meet have no way between them to push square to.
                halved.Add(span > 1e-6f ? middle + PickAside((end - start) / span) * push : middle);
            }

            halved.Add(points[^1]);
            points.Clear();
            points.AddRange(halved);
        }

        return [.. points];
    }

    // A way at random square to the given one, which must be of unit length.
    private Vector3F PickAside(Vector3F way)
    {
        while (true)
        {
            var guess = new Vector3F(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1);
            var square = guess - way * Vector3F.Dot(guess, way);
            var length = square.Length();
            if (length > 1e-3f)
            {
                return square / length;
            }
        }
    }
}
