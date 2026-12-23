using System;

namespace Adamantium.Graphics.Core;

/// <summary>The triangles of one mesh as rays find them, shared by all its copies in a <see cref="RayTracingScene"/>.
/// It keeps their positions itself, apart from the buffers it is made of. Disposed of while frames may still trace it,
/// it goes by <see cref="IGraphicsDevice.AddToDeferDisposeQueue"/>; a scene is not traced again until it is built
/// without it.</summary>
public sealed class RayTracingGeometry : GraphicsResource
{
    private const uint Corners = 3;
    private const uint PositionSize = 3 * sizeof(float);

    private RayTracingGeometry(IGraphicsDevice device, IRayTracingGeometryImplementation implementation, string name)
        : base(device, name)
    {
        Implementation = implementation;
    }

    public IRayTracingGeometryImplementation Implementation { get; }

    public override ulong DeviceMemoryBytes => Implementation.DeviceMemoryBytes;

    /// <summary>The triangles every three of <paramref name="vertices"/> make; a vertex begins with its position, three
    /// floats. What the frame being recorded writes into the buffer is not in them.</summary>
    /// <exception cref="ArgumentException">These are no triangles.</exception>
    /// <exception cref="NotSupportedException">The device traces no rays
    /// (<see cref="IMainGraphicsDevice.IsRayTracingEnabled"/>).</exception>
    public static RayTracingGeometry New(IGraphicsDevice device, IBuffer vertices, string name = "")
    {
        CheckVertices(vertices);
        CheckCorners(vertices, nameof(vertices));
        var implementation = device.CreateRayTracingGeometryImplementation();
        implementation.Build(vertices);
        return new RayTracingGeometry(device, implementation, name);
    }

    /// <summary>The triangles 32-bit <paramref name="indices"/> make of <paramref name="vertices"/>; a vertex begins
    /// with its position, three floats. What the frame being recorded writes into the buffers is not in them.</summary>
    /// <exception cref="ArgumentException">These are no triangles.</exception>
    /// <exception cref="NotSupportedException">The device traces no rays
    /// (<see cref="IMainGraphicsDevice.IsRayTracingEnabled"/>).</exception>
    public static RayTracingGeometry New(IGraphicsDevice device, IBuffer vertices, IBuffer indices, string name = "")
    {
        CheckVertices(vertices);
        if (indices.ElementSize != sizeof(uint))
        {
            throw new ArgumentException($"An index is 4 bytes, not {indices.ElementSize}.", nameof(indices));
        }

        CheckCorners(indices, nameof(indices));
        var implementation = device.CreateRayTracingGeometryImplementation();
        implementation.Build(vertices, indices);
        return new RayTracingGeometry(device, implementation, name);
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Implementation.Dispose();
        }

        base.Dispose(disposeManagedResources);
    }

    private static void CheckVertices(IBuffer vertices)
    {
        if (vertices.ElementSize < PositionSize || vertices.ElementSize % sizeof(float) != 0)
        {
            throw new ArgumentException($"A vertex of {vertices.ElementSize} bytes does not begin with three floats.",
                nameof(vertices));
        }
    }

    private static void CheckCorners(IBuffer corners, string name)
    {
        if (corners.ElementCount == 0 || corners.ElementCount % Corners != 0)
        {
            throw new ArgumentException($"Triangles have three corners each; {corners.ElementCount} make none.", name);
        }
    }
}
