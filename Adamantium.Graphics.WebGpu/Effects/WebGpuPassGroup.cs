using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>One bind group of a pass: its layout, its bindings, and the groups made of what was bound.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuPassGroup : IDisposable
{
    private const int CrowdedCount = 64;
    private const ulong ForgottenFrames = 120;

    private readonly GpuDevice _device;
    private readonly GpuBindGroupEntry[] _entries;
    private readonly Dictionary<object[], (GpuBindGroup Group, ulong Frame)> _made = new(new SameObjects());

    public WebGpuPassGroup(GpuDevice device, WebGpuBinding[] bindings, int[] resources, GpuShaderStage[] stages)
    {
        _device = device;
        _entries = new GpuBindGroupEntry[bindings.Length];
        Bindings = bindings;
        Resources = resources;
        var entries = new GpuBindGroupLayoutEntry[bindings.Length];
        for (var i = 0; i < entries.Length; i++)
        {
            entries[i] = bindings[i].ToLayoutEntry(stages[i]);
        }

        Layout = device.CreateBindGroupLayout(new GpuBindGroupLayoutDescriptor { Entries = entries });
    }

    public WebGpuBinding[] Bindings { get; }

    public int[] Resources { get; }

    public GpuBindGroupLayout Layout { get; }

    /// <summary>The group of <paramref name="bound"/>, one a binding; a uniform buffer has a size too.</summary>
    public GpuBindGroup Take(object[] bound, ulong[] sizes, ulong frame)
    {
        if (_made.TryGetValue(bound, out var made))
        {
            if (made.Frame != frame)
            {
                _made[bound] = (made.Group, frame);
            }

            return made.Group;
        }

        if (_made.Count >= CrowdedCount)
        {
            ForgetUnused(frame);
        }

        var group = Create(bound, sizes);
        _made.Add((object[])bound.Clone(), (group, frame));
        return group;
    }

    public void Dispose()
    {
        foreach (var (group, _) in _made.Values)
        {
            group.Dispose();
        }

        _made.Clear();
        Layout.Dispose();
    }

    /// <summary>A group of <paramref name="bound"/> used once, which the caller disposes.</summary>
    public GpuBindGroup Create(object[] bound, ulong[] sizes)
    {
        for (var i = 0; i < _entries.Length; i++)
        {
            _entries[i] = new GpuBindGroupEntry
            {
                Binding = Bindings[i].Binding,
                Resource = bound[i] switch
                {
                    GpuTextureView view => view,
                    GpuSampler sampler => sampler,
                    GpuBuffer buffer when sizes[i] > 0 => new GpuBufferBinding { Buffer = buffer, Size = sizes[i] },
                    GpuBuffer buffer => new GpuBufferBinding { Buffer = buffer },
                    var other => throw new NotSupportedException($"{other?.GetType().Name} is not bound to a shader.")
                }
            };
        }

        return _device.CreateBindGroup(new GpuBindGroupDescriptor { Layout = Layout, Entries = _entries });
    }

    private void ForgetUnused(ulong frame)
    {
        List<object[]> unused = [];
        foreach (var (bound, (_, last)) in _made)
        {
            if (last + ForgottenFrames < frame)
            {
                unused.Add(bound);
            }
        }

        foreach (var bound in unused)
        {
            _made.Remove(bound, out var made);
            made.Group.Dispose();
        }
    }

    private sealed class SameObjects : IEqualityComparer<object[]>
    {
        public bool Equals(object[] left, object[] right)
        {
            for (var i = 0; i < left.Length; i++)
            {
                if (!ReferenceEquals(left[i], right[i])) return false;
            }

            return true;
        }

        public int GetHashCode(object[] bound)
        {
            var hash = 17;
            foreach (var item in bound)
            {
                hash = hash * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item);
            }

            return hash;
        }
    }
}
