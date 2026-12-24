using System.Runtime.CompilerServices;
using Adamantium.Core;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.Rendering;

/// <summary>A skinned mesh where its joints carry it, for rays: one for each skin, as each stands its own way. Until
/// the first <see cref="Pose"/> it has no vertices to read.</summary>
internal sealed class PosedGeometry : DisposableObject
{
    // As the shader's groups are.
    private const uint GroupVertices = 64;

    private readonly IGraphicsDevice _device;
    private readonly RenderGeometry _skinned;
    // Whether a frame drawn to its end has posed it, and whether the one being drawn has.
    private bool _hasPose;
    private bool _isPosed;

    /// <param name="device">The device it is posed and traced on.</param>
    /// <param name="skinned">The mesh as it was bound, of <see cref="SkinnedMeshVertex"/>, made ready by
    /// <see cref="RenderGeometry.PrepareRayCorners"/>.</param>
    public PosedGeometry(IGraphicsDevice device, RenderGeometry skinned)
    {
        _device = device;
        _skinned = skinned;
        Vertices = ToDispose(Buffer.New<MeshVertex>(device, skinned.VertexBuffer.ElementCount,
            BufferUsageFlags.StorageBuffer, BufferMemoryUsage.GpuOnly));
        try
        {
            PreviousVertices = ToDispose(Buffer.New<Vector3F>(device, skinned.VertexBuffer.ElementCount,
                BufferUsageFlags.StorageBuffer, BufferMemoryUsage.GpuOnly));
            Rays = ToDispose(RayTracingGeometry.NewMovable(device, skinned.VertexBuffer, skinned.RayCorners,
                "Posed mesh"));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Its vertices, <see cref="MeshVertex"/>.</summary>
    public IBuffer Vertices { get; }

    /// <summary>Where each vertex stood in the previous pose, a place alone.</summary>
    public IBuffer PreviousVertices { get; }

    /// <summary>The corners of its triangles, three to each.</summary>
    public IBuffer Corners => _skinned.RayCorners;

    public RayTracingGeometry Rays { get; }

    /// <summary>Where its joints begin among the frame's palettes.</summary>
    public uint FirstJoint { get; set; }

    public uint JointCount { get; set; }

    /// <summary>Whether the frame being drawn has a copy of it.</summary>
    public bool IsWanted { get; set; }

    /// <summary>Keeps the pose of the frame ended for the next to tell what moved, where the frame came to pose it.
    /// </summary>
    public void KeepPose()
    {
        _hasPose |= _isPosed;
        _isPosed = false;
    }

    /// <summary>Puts it where its joints carry it, for what the frame records after.</summary>
    /// <param name="effect">What poses it.</param>
    /// <param name="palettes">The address of the frame's palettes.</param>
    public void Pose(PosingEffect effect, ulong palettes)
    {
        var count = (uint)Vertices.ElementCount;
        effect.Skinned.SetValue(_skinned.VertexBuffer.GetDeviceAddress());
        effect.Posed.SetValue(Vertices.GetDeviceAddress());
        effect.PreviousVertices.SetValue(PreviousVertices.GetDeviceAddress());
        effect.HasPreviousPose.SetValue(_hasPose ? 1u : 0u);
        effect.VertexCount.SetValue(count);
        effect.Joints.SetValue(palettes + FirstJoint * (ulong)Unsafe.SizeOf<Matrix4x4F>());
        effect.JointCount.SetValue(JointCount);
        effect.PosingVerticesPass.Apply();
        // A frame in flight may still read them.
        _device.BufferBarrier(Vertices, PipelineStages.FragmentShader | PipelineStages.ComputeShader,
            MemoryAccess.ShaderRead, PipelineStages.ComputeShader, MemoryAccess.ShaderRead | MemoryAccess.ShaderWrite);
        _device.BufferBarrier(PreviousVertices, PipelineStages.FragmentShader, MemoryAccess.ShaderRead,
            PipelineStages.ComputeShader, MemoryAccess.ShaderWrite);
        _device.Dispatch((count + GroupVertices - 1) / GroupVertices);
        _device.BufferBarrier(Vertices, PipelineStages.ComputeShader, MemoryAccess.ShaderWrite,
            PipelineStages.FragmentShader | PipelineStages.ComputeShader, MemoryAccess.ShaderRead);
        _device.BufferBarrier(PreviousVertices, PipelineStages.ComputeShader, MemoryAccess.ShaderWrite,
            PipelineStages.FragmentShader, MemoryAccess.ShaderRead);
        Rays.Move(Vertices, Corners);
        _isPosed = true;
    }
}
