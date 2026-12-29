using System;

namespace Adamantium.Graphics.Core;

/// <summary>The triangles of a <see cref="RayTracingGeometry"/> on its device, ordered for rays to find.</summary>
public interface IRayTracingGeometryImplementation : IDisposable
{
    ulong DeviceMemoryBytes { get; }

    /// <summary>Takes every three vertices as a triangle, ahead of the frame being recorded. A vertex begins with its
    /// position, three floats.</summary>
    void Build(IBuffer vertices);

    /// <summary>As <see cref="Build(IBuffer)"/>, the vertices of the triangles named by 32-bit
    /// <paramref name="indices"/>; whether <see cref="Move"/> is to be called on them.</summary>
    void Build(IBuffer vertices, IBuffer indices, bool isMovable);

    /// <summary>Takes the same triangles where <paramref name="vertices"/> are, for what is recorded after.</summary>
    void Move(IBuffer vertices, IBuffer indices);
}
