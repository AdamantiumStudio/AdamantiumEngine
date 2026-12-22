using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>The layouts, blends and depth tests met on a graphics card, one object each: pipelines compare references.</summary>
internal sealed class MetalKnownStates(Device device) : IDisposable
{
    private readonly Lock _sync = new();
    private readonly List<MetalTargetLayout> _targets = [];
    private readonly List<MetalVertexLayout> _vertices = [];
    private readonly List<BlendEquation[]> _blends = [];
    private readonly Dictionary<MetalDepthState, DepthStencilState> _depths = [];

    /// <summary>The layout of targets of these formats and samples.</summary>
    public MetalTargetLayout GetTargets(ReadOnlySpan<MetalPixelFormat> colors, uint samples)
    {
        lock (_sync)
        {
            foreach (var known in _targets)
            {
                if (known.Matches(colors, samples))
                {
                    return known;
                }
            }

            var layout = new MetalTargetLayout(colors.ToArray(), samples);
            _targets.Add(layout);
            return layout;
        }
    }

    /// <summary>The layout of vertex buffers of these structures.</summary>
    public MetalVertexLayout GetVertices(ReadOnlySpan<Type> types)
    {
        lock (_sync)
        {
            foreach (var known in _vertices)
            {
                if (known.Types.SequenceEqual(types))
                {
                    return known;
                }
            }

            var layout = new MetalVertexLayout(types);
            _vertices.Add(layout);
            return layout;
        }
    }

    /// <summary>A copy of <paramref name="blends"/> no one changes; null for none.</summary>
    public BlendEquation[] GetBlends(BlendEquation[] blends)
    {
        if (blends == null)
        {
            return null;
        }

        lock (_sync)
        {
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

    /// <summary>Metal's object for <paramref name="depth"/>.</summary>
    public DepthStencilState GetDepth(in MetalDepthState depth)
    {
        lock (_sync)
        {
            if (!_depths.TryGetValue(depth, out var made))
            {
                made = depth.Create(device);
                _depths.Add(depth, made);
            }

            return made;
        }
    }

    public void Dispose()
    {
        foreach (var depth in _depths.Values)
        {
            depth.Dispose();
        }

        _depths.Clear();
    }
}
