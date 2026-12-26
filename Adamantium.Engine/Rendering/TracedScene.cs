using System;
using System.Collections.Generic;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>What the rays of a view meet: the copies of meshes, in the camera's view or out of it, and the skinned ones
/// where their joints carry them. Gathered anew each frame.</summary>
internal sealed class TracedScene : DisposableObject
{
    private readonly IGraphicsDevice _device;
    private readonly PosingEffect _posing;
    // Of each copy, in the order of the copies.
    private readonly List<Entity> _owners = [];
    private readonly List<RayTracingInstance> _places = [];
    private readonly List<MeshInstance> _copies = [];
    private readonly List<RayMesh> _meshes = [];
    // Each stays while every frame has a copy of it.
    private readonly Dictionary<(Skin Skin, RenderGeometry Mesh), PosedGeometry> _posed = [];

    public TracedScene(IGraphicsDevice device)
    {
        _device = device;
        _posing = ToDispose(new PosingEffect(device));
        Structure = ToDispose(RayTracingScene.New(device, "Scene for rays"));
    }

    /// <summary>What a shader sends its rays through, once it is built.</summary>
    public RayTracingScene Structure { get; }

    /// <summary>The address of the frame's copies, as the rays number them; known once it is built.</summary>
    public ulong CopiesAddress { get; private set; }

    /// <summary>The address of the <see cref="RayMesh"/> of each copy; known once it is built.</summary>
    public ulong MeshesAddress { get; private set; }

    public ReadOnlySpan<MeshInstance> Copies => CollectionsMarshal.AsSpan(_copies);

    /// <summary>The entity of each copy.</summary>
    public ReadOnlySpan<Entity> Owners => CollectionsMarshal.AsSpan(_owners);

    /// <summary>Adds a copy of a mesh to this frame's scene.</summary>
    /// <param name="owner">Whose copy it is, the same from frame to frame.</param>
    /// <param name="geometry">Its mesh, made ready by <see cref="RenderGeometry.PrepareRays"/>.</param>
    /// <param name="copy">The copy as the usual passes draw it.</param>
    /// <param name="material">What it is made of; null for the engine's own.</param>
    /// <param name="culledTurn">As <see cref="RayMesh.CulledTurn"/>.</param>
    public void Add(Entity owner, RenderGeometry geometry, in MeshInstance copy, Material material, float culledTurn)
    {
        Add(owner, geometry.Rays, geometry.VertexBuffer, geometry.RayCorners, 0, copy, material, culledTurn);
    }

    /// <summary>Adds a copy of a mesh as <see cref="Add(Entity, RenderGeometry, in MeshInstance, Material, float)"/>
    /// does, where its joints carry it.</summary>
    /// <param name="owner">Whose copy it is, the same from frame to frame.</param>
    /// <param name="geometry">Its mesh as it was bound, made ready by <see cref="RenderGeometry.PrepareRayCorners"/>.
    /// </param>
    /// <param name="skin">What it bends with.</param>
    /// <param name="copy">The copy as the usual passes draw it, its joints with it.</param>
    /// <param name="material">What it is made of; null for the engine's own.</param>
    /// <param name="culledTurn">As <see cref="RayMesh.CulledTurn"/>.</param>
    public void AddSkinned(Entity owner, RenderGeometry geometry, Skin skin, in MeshInstance copy, Material material,
        float culledTurn)
    {
        if (!_posed.TryGetValue((skin, geometry), out var posed))
        {
            posed = new PosedGeometry(_device, geometry);
            _posed.Add((skin, geometry), posed);
        }

        posed.FirstJoint = copy.PaletteFirst;
        posed.JointCount = copy.PaletteCount;
        posed.IsWanted = true;
        Add(owner, posed.Rays, posed.Vertices, posed.Corners, posed.PreviousVertices.GetDeviceAddress(), copy,
            material, culledTurn);
    }

    /// <summary>Lets go of the posed meshes the frame has no copy of: once all of its copies are added.</summary>
    public void LetGoOfUnwanted()
    {
        foreach (var (place, posed) in _posed)
        {
            if (!posed.IsWanted)
            {
                _posed.Remove(place);
                _device.AddToDeferDisposeQueue(posed);
            }
        }
    }

    /// <summary>Adds to <paramref name="hash"/> all the rays can meet, for a change of it to be told.</summary>
    /// <param name="hash">What takes it.</param>
    /// <param name="palettes">The joints of the frame's skins.</param>
    public void AddTo(XxHash128 hash, ReadOnlySpan<Matrix4x4F> palettes)
    {
        hash.Append(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_copies)));
        hash.Append(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_meshes)));
        foreach (var posed in _posed.Values)
        {
            hash.Append(MemoryMarshal.AsBytes(palettes.Slice((int)posed.FirstJoint, (int)posed.JointCount)));
        }
    }

    /// <summary>Puts the skinned meshes where their joints carry them, before the scene is built of them. Until a joint
    /// moves they stand as they did.</summary>
    /// <param name="palettes">The joints of the frame's skins on the card.</param>
    public void Pose(ulong palettes)
    {
        foreach (var posed in _posed.Values)
        {
            posed.Pose(_posing, palettes);
        }
    }

    /// <summary>Builds what the rays are sent through of the copies added, for the passes after.</summary>
    public void Build()
    {
        // Before anything is uploaded: it goes ahead of the pass that traces it.
        Structure.Build(CollectionsMarshal.AsSpan(_places));
        CopiesAddress = _device.UploadFrameData<MeshInstance>(CollectionsMarshal.AsSpan(_copies));
        MeshesAddress = _device.UploadFrameData<RayMesh>(CollectionsMarshal.AsSpan(_meshes));
    }

    /// <summary>Keeps the poses of the frame ended: only now, as one broken off posed nothing.</summary>
    public void KeepPoses()
    {
        foreach (var posed in _posed.Values)
        {
            posed.KeepPose();
        }
    }

    /// <summary>Forgets the copies added, for the next frame to add its own.</summary>
    public void ForgetCopies()
    {
        _owners.Clear();
        _places.Clear();
        _copies.Clear();
        _meshes.Clear();
        foreach (var posed in _posed.Values)
        {
            posed.IsWanted = false;
        }
    }

    /// <summary>Lets go of all the posed meshes once no frame in flight reads them: nothing sends rays any more. Before
    /// a frame adds its copies only.</summary>
    public void LetGoOfPosed()
    {
        foreach (var posed in _posed.Values)
        {
            _device.AddToDeferDisposeQueue(posed);
        }

        _posed.Clear();
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            LetGoOfPosed();
        }

        base.Dispose(disposeManagedResources);
    }

    private void Add(Entity owner, RayTracingGeometry rays, IBuffer vertices, IBuffer corners, ulong previousVertices,
        in MeshInstance copy, Material material, float culledTurn)
    {
        var isSeeThrough = material?.AlphaMode == AlphaMode.Blend;
        _owners.Add(owner);
        _places.Add(new RayTracingInstance(rays, copy.World, !isSeeThrough && copy.AlphaCutoff <= 0f));
        _copies.Add(copy);
        _meshes.Add(new RayMesh(vertices.GetDeviceAddress(), corners.GetDeviceAddress(), previousVertices,
            isSeeThrough ? 1u : 0u, material?.Lighting == LightingModel.PBR ? 1u : 0u, culledTurn));
    }
}
