namespace Adamantium.Multiverse;

/// <summary>The size of an output's frame, in pixels, and how many of them make a point.</summary>
public readonly record struct OutputSize(uint Width, uint Height, float PixelsPerPoint);
