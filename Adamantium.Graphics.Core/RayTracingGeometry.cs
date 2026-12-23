using System;

namespace Adamantium.Graphics.Core;

/// <summary>The triangles of one mesh as rays find them, shared by all its copies in a <see cref="RayTracingScene"/>.
/// It keeps their positions itself, apart from the buffers it is made of; a mesh that bends has one of its own for each
/// pose, made by <see cref="NewMovable"/>. Disposed of while frames may still trace it, it goes by
/// <see cref="IGraphicsDevice.AddToDeferDisposeQueue"/>; a scene is not traced again until it is built without it.
/// </summary>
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

    // How many vertices and corners may move; none where they may not.
    private ulong MovableVertices { get; init; }

    private ulong MovableCorners { get; init; }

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
    public static RayTracingGeometry New(IGraphicsDevice device, IBuffer vertices, IBuffer indices, string name = "") =>
        new(device, BuildOf(device, vertices, indices, false), name);

    /// <summary>As <see cref="New(IGraphicsDevice, IBuffer, IBuffer, string)"/>, of triangles whose corners
    /// <see cref="Move"/> then moves. Rays find them slower, the more so the further they have gone from where they
    /// were made.</summary>
    /// <exception cref="ArgumentException">These are no triangles.</exception>
    /// <exception cref="NotSupportedException">The device traces no rays
    /// (<see cref="IMainGraphicsDevice.IsRayTracingEnabled"/>).</exception>
    public static RayTracingGeometry NewMovable(IGraphicsDevice device, IBuffer vertices, IBuffer indices,
        string name = "") => new(device, BuildOf(device, vertices, indices, true), name)
    {
        MovableVertices = vertices.ElementCount, MovableCorners = indices.ElementCount
    };

    /// <summary>Takes the same triangles where <paramref name="vertices"/> are: within a frame, or a compute recorded
    /// aside, for the scenes built after it. What is written into the buffer before this call is taken. If the frame is
    /// broken off, they stay where they were.</summary>
    /// <param name="vertices">As many as it was made of; each begins with its position, three floats.</param>
    /// <param name="indices">The ones it was made of.</param>
    /// <exception cref="InvalidOperationException">It was not made by <see cref="NewMovable"/>.</exception>
    /// <exception cref="ArgumentException">These are other triangles.</exception>
    public void Move(IBuffer vertices, IBuffer indices)
    {
        if (MovableCorners == 0)
        {
            throw new InvalidOperationException("These triangles were made to stay where they are.");
        }

        CheckVertices(vertices);
        CheckIndices(indices);
        CheckCount(vertices, MovableVertices, nameof(vertices));
        CheckCount(indices, MovableCorners, nameof(indices));

        Implementation.Move(vertices, indices);
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Implementation.Dispose();
        }

        base.Dispose(disposeManagedResources);
    }

    private static IRayTracingGeometryImplementation BuildOf(IGraphicsDevice device, IBuffer vertices, IBuffer indices,
        bool isMovable)
    {
        CheckVertices(vertices);
        CheckIndices(indices);
        var implementation = device.CreateRayTracingGeometryImplementation();
        implementation.Build(vertices, indices, isMovable);
        return implementation;
    }

    private static void CheckIndices(IBuffer indices)
    {
        if (indices.ElementSize != sizeof(uint))
        {
            throw new ArgumentException($"An index is 4 bytes, not {indices.ElementSize}.", nameof(indices));
        }

        CheckCorners(indices, nameof(indices));
    }

    private static void CheckVertices(IBuffer vertices)
    {
        if (vertices.ElementSize < PositionSize || vertices.ElementSize % sizeof(float) != 0)
        {
            throw new ArgumentException($"A vertex of {vertices.ElementSize} bytes does not begin with three floats.",
                nameof(vertices));
        }
    }

    private static void CheckCount(IBuffer buffer, ulong count, string name)
    {
        if (buffer.ElementCount != count)
        {
            throw new ArgumentException($"It was made of {count} {name}, not {buffer.ElementCount}.", name);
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
