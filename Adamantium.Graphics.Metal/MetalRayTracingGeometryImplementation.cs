using System;
using Adamantium.Graphics.Core;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>The triangles of a mesh on Metal, built aside from any frame.</summary>
internal sealed class MetalRayTracingGeometryImplementation(MetalMainGraphicsDevice main)
    : IRayTracingGeometryImplementation
{
    private const uint Corners = 3;

    private MetalRayStructure _structure;

    public MetalRayStructure Structure =>
        _structure ?? throw new ObjectDisposedException(nameof(RayTracingGeometry));

    public ulong DeviceMemoryBytes => _structure?.Size ?? 0;

    public void Build(IBuffer vertices)
    {
        using var pool = AutoreleasePool.Create();
        using var triangles = new AccelerationStructureTriangleGeometryDescriptor
        {
            TriangleCount = vertices.ElementCount / Corners
        };
        Build(triangles, vertices);
    }

    public void Build(IBuffer vertices, IBuffer indices)
    {
        using var pool = AutoreleasePool.Create();
        using var triangles = new AccelerationStructureTriangleGeometryDescriptor
        {
            TriangleCount = indices.ElementCount / Corners, IndexType = IndexType.UInt32,
            IndexBuffer = GetRange(indices)
        };
        Build(triangles, vertices);
    }

    public void Dispose()
    {
        _structure?.Dispose();
        _structure = null;
    }

    private static BufferRange GetRange(IBuffer buffer) =>
        new() { BufferAddress = buffer.Metal.Memory.Address, Length = buffer.TotalSize };

    private void Build(AccelerationStructureTriangleGeometryDescriptor triangles, IBuffer vertices)
    {
        triangles.VertexBuffer = GetRange(vertices);
        triangles.VertexStride = vertices.ElementSize;
        triangles.VertexFormat = AttributeFormat.Float3;
        // A ray that counts what it passes through is told of each triangle once.
        triangles.AllowDuplicateIntersectionFunctionInvocation = false;
        using var descriptor = new PrimitiveAccelerationStructureDescriptor
        {
            GeometryDescriptors = [triangles], Usage = AccelerationStructureUsage.PreferFastIntersection
        };

        _structure = MetalRayStructure.BuildAside(main, descriptor);
    }
}
