using System;
using Adamantium.Core;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.Rendering;

/// <summary>The meshlets of one geometry on the card, as the task and mesh shaders of <c>Meshlets.fxh</c> read them.
/// Owned by its <see cref="RenderGeometry"/>.</summary>
public sealed class MeshletGeometry : DisposableObject
{
    // As the task shader takes them.
    private const uint MeshletsPerTask = 32;
    // The task groups every card with mesh shaders launches in one draw: along one dimension, and in all.
    private const uint MostTasksAlong = 65535;
    private const uint MostTasks = 1 << 22;

    private readonly IBuffer _meshlets;
    private readonly IBuffer _vertices;
    private readonly IBuffer _triangles;

    internal MeshletGeometry(IGraphicsDevice device, MeshletSet set)
    {
        Count = (uint)set.Meshlets.Length;
        if (Count == 0)
        {
            return;
        }

        try
        {
            _meshlets = Upload(device, set.Meshlets);
            _vertices = Upload(device, set.Vertices);
            _triangles = Upload(device, set.Triangles);
        }
        catch
        {
            // Not at once: the card may still be filling those made.
            device.AddToDeferDisposeQueue(this);
            throw;
        }
    }

    /// <summary>How many meshlets it has.</summary>
    public uint Count { get; }

    /// <summary>The task groups that go through its meshlets once.</summary>
    public uint Tasks => (Count + MeshletsPerTask - 1) / MeshletsPerTask;

    /// <summary>The most copies one draw may have; 0 when it is not to be drawn by meshlets: it has none, or more than
    /// a card is sure to take.</summary>
    public uint MostCopies => Tasks is 0 or > MostTasksAlong ? 0 : Math.Min(MostTasksAlong, MostTasks / Tasks);

    /// <summary>Where the shaders find its <see cref="Meshlet"/>s.</summary>
    public ulong MeshletsAddress => _meshlets.GetDeviceAddress();

    /// <summary>Where the shaders find <see cref="MeshletSet.Vertices"/>.</summary>
    public ulong VerticesAddress => _vertices.GetDeviceAddress();

    /// <summary>Where the shaders find <see cref="MeshletSet.Triangles"/>.</summary>
    public ulong TrianglesAddress => _triangles.GetDeviceAddress();

    private IBuffer Upload<T>(IGraphicsDevice device, T[] data) where T : struct =>
        ToDispose(MeshGeometryCache.Uploaded(Buffer.New<T>(device, (ulong)data.Length,
            BufferUsageFlags.StorageBuffer | BufferUsageFlags.TransferDst, BufferMemoryUsage.GpuOnly), data));
}
