using System;
using System.Runtime.Versioning;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>What a rendering draws into, as pipelines see it: the formats of its targets and their samples.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuTargetLayout(GpuTextureFormat[] colors, GpuTextureFormat? depth, uint samples)
{
    public GpuTextureFormat[] Colors { get; } = colors;

    public GpuTextureFormat? Depth { get; } = depth;

    public bool HasStencil { get; } =
        depth is GpuTextureFormat.Depth24PlusStencil8 or GpuTextureFormat.Depth32FloatStencil8;

    public uint Samples { get; } = samples;

    /// <summary>Whether it is of these formats and samples.</summary>
    public bool Matches(ReadOnlySpan<GpuTextureFormat> colors, GpuTextureFormat? depth, uint samples) =>
        Samples == samples && Depth == depth && colors.SequenceEqual(Colors);
}
