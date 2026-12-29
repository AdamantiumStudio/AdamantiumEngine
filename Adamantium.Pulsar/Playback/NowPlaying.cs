namespace Adamantium.Pulsar.Playback;

/// <summary>What an <see cref="AudioPlayer"/> says of its track to the system, which shows it on the lock screen.
/// </summary>
internal sealed record NowPlaying
{
    /// <summary>Of a station, what it says plays now, and the station is the <see cref="Artist"/>.</summary>
    public string Title { get; init; }

    public string Artist { get; init; }

    public string Album { get; init; }

    public TimeSpan Duration { get; init; }

    /// <summary>Where in the track it is now: from here the system counts by itself, at <see cref="Rate"/>.</summary>
    public TimeSpan Position { get; init; }

    /// <summary>0 while no sound goes on.</summary>
    public double Rate { get; init; }

    public bool IsLive { get; init; }

    public bool CanPlayNext { get; init; }

    public bool CanPlayPrevious { get; init; }
}
