using System;

namespace Adamantium.Graphics.Core;

/// <summary>The copies of a <see cref="RayTracingScene"/> on its graphics device, ordered for rays to find.</summary>
public interface IRayTracingSceneImplementation : IDisposable
{
    ulong DeviceMemoryBytes { get; }

    /// <summary>Takes <paramref name="instances"/> in place of those before, for what is recorded after.</summary>
    void Build(ReadOnlySpan<RayTracingInstance> instances);
}
