using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.Rendering;

/// <summary>
/// GPU vertex and index buffers of one geometry in one vertex format. Every mesh with the same points, attributes and
/// indices draws with the same one - the copies of a model loaded twice or duplicated alike - so they can be drawn by one
/// instanced call. Owned by a <see cref="MeshGeometryCache"/>, never by an ECS component, and never changed: a mesh that
/// changes moves to another.
/// </summary>
public sealed class RenderGeometry : DisposableObject
{
    private readonly IBuffer _vertexBuffer;
    private readonly IBuffer _indexBuffer;
    // What the index buffer was made of, for the edges.
    private readonly int[] _indices;
    // The ends of its triangles' edges, two an edge, made when first drawn as a wireframe on a card that draws no triangle
    // as its edges.
    private IBuffer _edgeBuffer;

    internal RenderGeometry(IBuffer vertexBuffer, IBuffer indexBuffer, Type vertexType, PrimitiveType topology,
        int[] indices)
    {
        _indices = indices;
        _vertexBuffer = vertexBuffer == null ? null : ToDispose(vertexBuffer);
        _indexBuffer = indexBuffer == null ? null : ToDispose(indexBuffer);
        VertexType = vertexType;
        Topology = topology;
    }

    public Type VertexType { get; }
    public IBuffer VertexBuffer => _vertexBuffer;
    public IBuffer IndexBuffer => _indexBuffer;
    public PrimitiveType Topology { get; }
    public bool HasIndices => _indexBuffer != null;

    /// <summary>Applies the per-object render state, sets the vertex input, and issues the draw of
    /// <paramref name="instanceCount"/> copies. The caller applies the effect pass first. A wireframe is drawn as lines
    /// where the card draws no triangle as its edges: a depth bias does not move those.</summary>
    public void Draw(IGraphicsDevice device, in RenderState state, uint instanceCount = 1)
    {
        if (_vertexBuffer == null || _vertexBuffer.IsDisposed || instanceCount == 0)
        {
            return;
        }

        var topology = state.TopologyOverride ?? Topology;
        var edges = state.WireFrame && topology == Topology && !device.MainDevice.IsFillModeNonSolidEnabled
            ? Edges(device)
            : null;
        device.VertexType = VertexType;
        device.PrimitiveTopology = edges != null ? PrimitiveType.LineList : topology;
        state.Apply(device, state.WireFrame && edges == null ? FillMode.Wireframe : FillMode.Solid);

        if (edges != null)
        {
            device.DrawIndexed(_vertexBuffer, edges, instanceCount);
        }
        else if (HasIndices)
        {
            device.DrawIndexed(_vertexBuffer, _indexBuffer, instanceCount);
        }
        else
        {
            device.SetVertexBuffer(_vertexBuffer);
            device.Draw(_vertexBuffer.ElementCount, instanceCount);
        }
    }

    /// <summary>How many indices <see cref="DrawIndirect"/> draws: the first count of its arguments.</summary>
    public uint IndexCount => _indexBuffer == null ? 0 : (uint)_indexBuffer.ElementCount;

    /// <summary>The same with the counts of an indexed draw read from <paramref name="arguments"/> at
    /// <paramref name="offset"/> (<see cref="IDynamicStateDevice.DrawIndexedIndirect"/>). Nothing is drawn without
    /// indices, nor as a wireframe on a card that draws no triangle as its edges.</summary>
    public void DrawIndirect(IGraphicsDevice device, in RenderState state, IBuffer arguments, ulong offset)
    {
        if (_vertexBuffer == null || _vertexBuffer.IsDisposed || !HasIndices
            || state.WireFrame && !device.MainDevice.IsFillModeNonSolidEnabled)
        {
            return;
        }

        device.VertexType = VertexType;
        device.PrimitiveTopology = state.TopologyOverride ?? Topology;
        state.Apply(device, state.WireFrame ? FillMode.Wireframe : FillMode.Solid);
        device.DrawIndexedIndirect(_vertexBuffer, _indexBuffer, arguments, offset);
    }

    /// <summary>Its triangles in meshlets, for mesh shaders: there once <see cref="PrepareMeshlets"/> is called.
    /// </summary>
    public MeshletGeometry Meshlets { get; private set; }

    /// <summary>Uploads its <see cref="Meshlets"/> unless they are there already; <paramref name="mesh"/> is one of the
    /// meshes it draws. Gives whether it can be drawn by them.</summary>
    public bool PrepareMeshlets(IGraphicsDevice device, Mesh mesh)
    {
        Meshlets ??= ToDispose(new MeshletGeometry(device, mesh.GetMeshlets()));
        return Meshlets.MostCopies > 0;
    }

    /// <summary>Its triangles as rays find them: there once <see cref="PrepareRays"/> gives that they are.</summary>
    internal RayTracingGeometry Rays { get; private set; }

    /// <summary>The corners of its triangles, three to each: there once <see cref="PrepareRayCorners"/> gives that they
    /// are.</summary>
    internal IBuffer RayCorners { get; private set; }

    /// <summary>Makes its <see cref="Rays"/> unless they are there already. Gives whether rays can meet it: a mesh of
    /// lines or points they cannot.</summary>
    internal bool PrepareRays(IGraphicsDevice device)
    {
        if (Rays != null)
        {
            return true;
        }

        if (!PrepareRayCorners(device))
        {
            return false;
        }

        Rays = ToDispose(RayTracingGeometry.New(device, _vertexBuffer, RayCorners));
        return true;
    }

    /// <summary>Makes its <see cref="RayCorners"/> alone, as <see cref="PrepareRays"/> does: for a mesh that rays meet
    /// bent and not as it is.</summary>
    internal bool PrepareRayCorners(IGraphicsDevice device)
    {
        if (RayCorners != null)
        {
            return true;
        }

        if (_vertexBuffer == null)
        {
            return false;
        }

        var corners = Mesh.GatherTriangles(Topology, _indices, (int)_vertexBuffer.ElementCount);
        if (corners.Length == 0)
        {
            return false;
        }

        RayCorners = ToDispose(MeshGeometryCache.Uploaded(Buffer.New<int>(device, (ulong)corners.Length,
            BufferUsageFlags.StorageBuffer | BufferUsageFlags.TransferDst, BufferMemoryUsage.GpuOnly), corners));
        return true;
    }

    // The edges of its triangles; none when it is made of none.
    private IBuffer Edges(IGraphicsDevice device)
    {
        if (_edgeBuffer != null)
        {
            return _edgeBuffer;
        }

        var edges = EdgesOf(Mesh.GatherTriangles(Topology, _indices, (int)_vertexBuffer.ElementCount));
        if (edges.Length == 0)
        {
            return null;
        }

        _edgeBuffer = ToDispose(MeshGeometryCache.Uploaded(
            Buffer.Index.New<int>(device, (uint)edges.Length, BufferMemoryUsage.GpuOnly), edges));
        return _edgeBuffer;
    }

    // Each edge once, whichever triangles share it.
    private static int[] EdgesOf(int[] triangles)
    {
        var known = new HashSet<(int, int)>(triangles.Length / 2);
        var edges = new List<int>(triangles.Length);
        for (var corner = 0; corner < triangles.Length; corner++)
        {
            var from = triangles[corner];
            var to = triangles[corner % 3 == 2 ? corner - 2 : corner + 1];
            if (from == to || !known.Add((Math.Min(from, to), Math.Max(from, to))))
            {
                continue;
            }

            edges.Add(from);
            edges.Add(to);
        }

        return [.. edges];
    }
}
