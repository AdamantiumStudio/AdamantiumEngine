using System;

namespace Adamantium.ECS;

/// <summary>How long a change goes on showing: for a number of frames, or for a while - a camera's flight, an effect
/// playing out. One frame unless said otherwise.</summary>
public sealed class UniverseChangedEventArgs : EventArgs
{
    /// <summary>A change one frame shows.</summary>
    public static readonly UniverseChangedEventArgs OneFrame = new(1);

    /// <summary>A change one frame shows, of values worked out from others: see <see cref="IsWorkedOut"/>.</summary>
    public static readonly UniverseChangedEventArgs WorkedOut = new(1) { IsWorkedOut = true };

    /// <summary>A change the next <paramref name="frames"/> frames show.</summary>
    public UniverseChangedEventArgs(int frames)
    {
        Frames = frames;
    }

    /// <summary>A change that goes on showing for <paramref name="duration"/>.</summary>
    public UniverseChangedEventArgs(TimeSpan duration)
    {
        Duration = duration;
    }

    /// <summary>How many frames show the change.</summary>
    public int Frames { get; }

    /// <summary>Whether only values worked out from others changed, such as a sun turned by the hour: shown anew, with
    /// nothing in the scene edited.</summary>
    public bool IsWorkedOut { get; private init; }

    /// <summary>How long the change goes on showing.</summary>
    public TimeSpan Duration { get; }
}
