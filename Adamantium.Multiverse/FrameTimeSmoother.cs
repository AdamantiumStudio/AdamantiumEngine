namespace Adamantium.Multiverse;

/// <summary>Evens out the times of a loop's frames, run in bunches yet shown at an even pace; their sum stays the time
/// measured.</summary>
internal sealed class FrameTimeSmoother
{
    /// <summary>A frame of so many seconds or more is a gap, not an uneven frame: given as it is.</summary>
    public const double Gap = 0.15;

    private const double Share = 0.25;

    private double smoothed;

    /// <summary>The time to give a frame measured to have taken <paramref name="seconds"/>.</summary>
    public double Next(double seconds)
    {
        if (seconds >= Gap)
        {
            return seconds;
        }

        smoothed = smoothed > 0 ? smoothed + (seconds - smoothed) * Share : seconds;
        return smoothed;
    }

    /// <summary>Starts over: the frames before say nothing of those to come.</summary>
    public void Restart() => smoothed = 0;
}
