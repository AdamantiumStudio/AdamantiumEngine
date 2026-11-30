using System.Collections.Generic;

namespace Adamantium.ECS.Components;

/// <summary>The icons a game's component can name in <see cref="InspectorComponentAttribute.Icon"/>: outlines the editor
/// draws in the color of the component's namespace, on a tile of a dark tone of it. A game draws its own in a file of
/// icons its code project names, and names their keys the same way; a key that is neither - or no icon - is drawn as
/// <see cref="Code"/>.</summary>
public static class GameIcons
{
    /// <summary>Angle brackets around a slash: code of the game's own.</summary>
    public const string Code = "GameCodeIcon";

    /// <summary>A turning arrow: something that spins or turns.</summary>
    public const string Rotate = "GameRotateIcon";

    /// <summary>A crosshair: aiming, a target.</summary>
    public const string Target = "GameTargetIcon";

    /// <summary>A flag on a pole: a goal, a checkpoint.</summary>
    public const string Flag = "GameFlagIcon";

    /// <summary>A star: a score, a pickup.</summary>
    public const string Star = "GameStarIcon";

    /// <summary>A lightning bolt: energy, power.</summary>
    public const string Bolt = "GameBoltIcon";

    /// <summary>A heart: health, lives.</summary>
    public const string Heart = "GameHeartIcon";

    /// <summary>A person: a player or a character.</summary>
    public const string Person = "GamePersonIcon";

    /// <summary>An eye: seeing, a sensor, a camera's follow.</summary>
    public const string Eye = "GameEyeIcon";

    /// <summary>A clock: a timer, a schedule.</summary>
    public const string Clock = "GameClockIcon";

    /// <summary>A speaker: a sound.</summary>
    public const string Sound = "GameSoundIcon";

    /// <summary>A box with a plus: something that spawns.</summary>
    public const string Spawn = "GameSpawnIcon";

    /// <summary>Every one of them, <see cref="Code"/> first.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Code, Rotate, Target, Flag, Star, Bolt, Heart, Person, Eye, Clock, Sound, Spawn];
}
