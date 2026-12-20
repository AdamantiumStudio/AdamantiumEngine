using System;

namespace Adamantium.Graphics.Core;

/// <summary>How a color target blends a fragment into what it holds, for color and for alpha apart.</summary>
public readonly struct BlendEquation : IEquatable<BlendEquation>
{
    /// <summary>A blend of the given factors and operations, color first, then alpha.</summary>
    public BlendEquation(BlendingFactor sourceColor, BlendingFactor destinationColor, BlendingOperation colorOperation,
        BlendingFactor sourceAlpha, BlendingFactor destinationAlpha, BlendingOperation alphaOperation)
    {
        SourceColor = sourceColor;
        DestinationColor = destinationColor;
        ColorOperation = colorOperation;
        SourceAlpha = sourceAlpha;
        DestinationAlpha = destinationAlpha;
        AlphaOperation = alphaOperation;
    }

    public BlendingFactor SourceColor { get; }

    public BlendingFactor DestinationColor { get; }

    public BlendingOperation ColorOperation { get; }

    public BlendingFactor SourceAlpha { get; }

    public BlendingFactor DestinationAlpha { get; }

    public BlendingOperation AlphaOperation { get; }

    public bool Equals(BlendEquation other) =>
        SourceColor == other.SourceColor && DestinationColor == other.DestinationColor &&
        ColorOperation == other.ColorOperation && SourceAlpha == other.SourceAlpha &&
        DestinationAlpha == other.DestinationAlpha && AlphaOperation == other.AlphaOperation;

    public override bool Equals(object obj) => obj is BlendEquation other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(SourceColor, DestinationColor, ColorOperation, SourceAlpha, DestinationAlpha, AlphaOperation);

    public static bool operator ==(BlendEquation left, BlendEquation right) => left.Equals(right);

    public static bool operator !=(BlendEquation left, BlendEquation right) => !left.Equals(right);
}
