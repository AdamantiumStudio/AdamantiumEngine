using System;

namespace Adamantium.Engine.EntityServices;

/// <summary>Wheel notches spread over time: they set off gently, slow down to a stop and come out in full, notches added
/// on the way carried on from the speed there is. The same however long each frame takes.</summary>
internal sealed class ZoomGlide
{
    // A critically damped spring has gone 99% of its way once this many of its own times are past.
    private const double TimesToStop = 6.6;

    // Too little, in notches, to be seen.
    private const double Unseen = 0.002;

    private double left;
    // Of what is left, in notches a second.
    private double speed;

    /// <summary>Whether all the notches have come out.</summary>
    public bool IsOver => left == 0;

    /// <summary>Notches added to what is left.</summary>
    public void Add(double notches) => left += notches;

    /// <summary>What is left dropped.</summary>
    public void Stop()
    {
        left = 0;
        speed = 0;
    }

    /// <summary>The notches that come out over <paramref name="seconds"/>, where each turn of the wheel takes
    /// <paramref name="duration"/> seconds; all of them at once where that is nought.</summary>
    public double Advance(double seconds, double duration)
    {
        var before = left;
        if (duration <= 0)
        {
            Stop();
            return before;
        }

        var pull = TimesToStop / duration;
        var fading = Math.Exp(-pull * seconds);
        var push = (speed + pull * left) * seconds;
        left = (left + push) * fading;
        speed = (speed - pull * push) * fading;
        if (Math.Abs(left) < Unseen && Math.Abs(speed) < Unseen * pull)
        {
            Stop();
        }

        return before - left;
    }
}
