namespace Adamantium.ECS;

/// <summary>Where a <see cref="GameService"/> is in the game it plays.</summary>
public enum GameServiceState
{
    /// <summary>No game plays - or the last one's start failed.</summary>
    Stopped,

    /// <summary>A game starts: the service begins its state and starts its processors.</summary>
    Starting,

    /// <summary>A game plays.</summary>
    Playing,

    /// <summary>The game playing is paused.</summary>
    Paused,

    /// <summary>The game stops - or its start failed: the processors are stopped and the service's state let go with
    /// them, not taken apart piece by piece.</summary>
    Stopping,
}
