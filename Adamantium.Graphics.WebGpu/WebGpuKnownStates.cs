using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The layouts and blends met on a graphics card, one object each: pipelines compare references.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuKnownStates
{
    private readonly List<WebGpuTargetLayout> _targets = [];
    private readonly List<WebGpuVertexLayout> _vertices = [];
    private readonly List<BlendEquation[]> _blends = [];

    /// <summary>The layout of targets of these formats and samples.</summary>
    public WebGpuTargetLayout TargetsOf(ReadOnlySpan<GpuTextureFormat> colors, GpuTextureFormat? depth, uint samples)
    {
        foreach (var known in _targets)
        {
            if (known.Matches(colors, depth, samples))
            {
                return known;
            }
        }

        var layout = new WebGpuTargetLayout(colors.ToArray(), depth, samples);
        _targets.Add(layout);
        return layout;
    }

    /// <summary>The layout of vertex buffers of these structures.</summary>
    public WebGpuVertexLayout VerticesOf(ReadOnlySpan<Type> types)
    {
        foreach (var known in _vertices)
        {
            if (known.Types.SequenceEqual(types))
            {
                return known;
            }
        }

        var layout = new WebGpuVertexLayout(types);
        _vertices.Add(layout);
        return layout;
    }

    /// <summary>A copy of <paramref name="blends"/> no one changes; null for none.</summary>
    public BlendEquation[] BlendsOf(BlendEquation[] blends)
    {
        if (blends == null)
        {
            return null;
        }

        foreach (var known in _blends)
        {
            if (known.AsSpan().SequenceEqual(blends))
            {
                return known;
            }
        }

        var copy = (BlendEquation[])blends.Clone();
        _blends.Add(copy);
        return copy;
    }
}
