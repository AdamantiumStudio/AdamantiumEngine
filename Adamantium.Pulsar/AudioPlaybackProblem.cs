namespace Adamantium.Pulsar;

/// <summary>Why a station did not play, or stopped by itself: what a player says, in its own words.</summary>
public enum AudioPlaybackProblem
{
    None,

    /// <summary>It could not be reached, or did not answer.</summary>
    Unreachable,

    /// <summary>It sends AAC, which is not played.</summary>
    Aac,

    /// <summary>The address is a list of other addresses, not a station's stream.</summary>
    Playlist,

    /// <summary>What it sends is no sound that plays.</summary>
    NotSound,

    /// <summary>It dropped, and did not come back.</summary>
    Lost,

    /// <summary>Connected again, its sound was of another format.</summary>
    FormatChanged,

    /// <summary>The engine had no voice to spare.</summary>
    NoVoice,
}
