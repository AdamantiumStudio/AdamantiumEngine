using System;
using Adamantium.Graphics.Core;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>The triangles of a mesh on Metal, built aside from any frame and moved within one.</summary>
internal sealed class MetalRayTracingGeometryImplementation(MetalGraphicsDevice device)
    : IRayTracingGeometryImplementation
{
    private const uint Corners = 3;

    private MetalRayStructure _structure;
    // What moving them takes; none where they stay, or where Metal needs none.
    private MetalMemory _scratch;

    public MetalRayStructure Structure =>
        _structure ?? throw new ObjectDisposedException(nameof(RayTracingGeometry));

    public ulong DeviceMemoryBytes => (_structure?.Size ?? 0) + (_scratch?.Size ?? 0);

    public void Build(IBuffer vertices)
    {
        using var pool = AutoreleasePool.Create();
        using var triangles = Describe(vertices);
        triangles.TriangleCount = vertices.ElementCount / Corners;
        using var descriptor = Describe(triangles, false);
        _structure = MetalRayStructure.BuildAside(device.MainDevice, descriptor);
    }

    public void Build(IBuffer vertices, IBuffer indices, bool isMovable)
    {
        using var pool = AutoreleasePool.Create();
        using var triangles = Describe(vertices, indices);
        using var descriptor = Describe(triangles, isMovable);
        var main = device.MainDevice;
        var scratchSize = isMovable ? main.Device.AccelerationStructureSizes(descriptor).RefitScratchBufferSize : 0;
        _structure = MetalRayStructure.BuildAside(main, descriptor);
        try
        {
            _scratch = scratchSize > 0 ? main.AllocateMemory(scratchSize) : null;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Move(IBuffer vertices, IBuffer indices)
    {
        var structure = Structure.Handle;
        // Opened first: outside a frame it refuses, with nothing made yet.
        var commands = device.OpenTransfers();
        using var pool = AutoreleasePool.Create();
        using var triangles = Describe(vertices, indices);
        using var descriptor = Describe(triangles, true);
        var scratch = _scratch == null
            ? default
            : new BufferRange { BufferAddress = _scratch.Address, Length = _scratch.Size };
        commands.RefitAccelerationStructure(structure, descriptor, structure, scratch);
    }

    public void Dispose()
    {
        _structure?.Dispose();
        _structure = null;
        _scratch?.Dispose();
        _scratch = null;
    }

    private static BufferRange GetRange(IBuffer buffer) =>
        new() { BufferAddress = buffer.Metal.Memory.Address, Length = buffer.TotalSize };

    private static AccelerationStructureTriangleGeometryDescriptor Describe(IBuffer vertices) => new()
    {
        VertexBuffer = GetRange(vertices), VertexStride = vertices.ElementSize, VertexFormat = AttributeFormat.Float3,
        // A ray that counts what it passes through is told of each triangle once.
        AllowDuplicateIntersectionFunctionInvocation = false
    };

    private static AccelerationStructureTriangleGeometryDescriptor Describe(IBuffer vertices, IBuffer indices)
    {
        var triangles = Describe(vertices);
        triangles.TriangleCount = indices.ElementCount / Corners;
        triangles.IndexType = IndexType.UInt32;
        triangles.IndexBuffer = GetRange(indices);
        return triangles;
    }

    private static PrimitiveAccelerationStructureDescriptor Describe(
        AccelerationStructureTriangleGeometryDescriptor triangles, bool isMovable) => new()
    {
        GeometryDescriptors = [triangles],
        Usage = isMovable
            ? AccelerationStructureUsage.PreferFastIntersection | AccelerationStructureUsage.Refit
            : AccelerationStructureUsage.PreferFastIntersection
    };
}
