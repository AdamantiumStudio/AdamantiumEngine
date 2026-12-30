namespace Adamantium.Engine.EntityServices;

/// <summary>How the edges in a high dynamic range scene are smoothed. A scene without it is drawn with its output's
/// samples whatever is selected, and so is one drawn by rays.</summary>
public enum AntiAliasing
{
    /// <summary>They are not: the quickest.</summary>
    Off,

    /// <summary>By the output's samples in every pixel: each edge is drawn that many times over.</summary>
    Multisampled,

    /// <summary>By the frames before, each of them drawn with one sample in another place of a pixel.</summary>
    Temporal
}
