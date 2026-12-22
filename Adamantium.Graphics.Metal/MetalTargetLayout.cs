using System;

namespace Adamantium.Graphics.Metal;

/// <summary>What a rendering draws into, as pipelines see it: the formats of its color targets and their samples.</summary>
internal sealed class MetalTargetLayout(MetalPixelFormat[] colors, uint samples)
{
    public MetalPixelFormat[] Colors { get; } = colors;

    public uint Samples { get; } = samples;

    /// <summary>Whether it is of these formats and samples.</summary>
    public bool Matches(ReadOnlySpan<MetalPixelFormat> colors, uint samples) =>
        Samples == samples && colors.SequenceEqual(Colors);
}
