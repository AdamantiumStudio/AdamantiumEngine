using System;
using System.Collections.Generic;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>One view of a scene drawn by rays: the copies they meet, and the mean of the frames drawn since what is
/// sent to the card last changed.</summary>
internal sealed class RayTracedView : DisposableObject
{
    /// <summary>The frames after which one more adds nothing to be seen: no ray is sent then until something changes.
    /// </summary>
    public const int MostFrames = 4096;

    private readonly IGraphicsDevice _device;
    private readonly RayTracingEffect _effect;
    private readonly RayTracingScene _scene;
    // Of each copy, in the order of the copies.
    private readonly List<Entity> _owners = [];
    private readonly List<RayTracingInstance> _places = [];
    private readonly List<MeshInstance> _copies = [];
    private readonly List<RayMesh> _meshes = [];
    private readonly PosingEffect _posing;
    // Each kept while every frame has a copy of it.
    private readonly Dictionary<(Skin Skin, RenderGeometry Mesh), PosedGeometry> _posed = [];
    // Each frame reads the mean from one and writes it into the other.
    private readonly IRenderTarget[] _means = new IRenderTarget[2];
    private readonly IRenderTarget[] _firstTargets = new IRenderTarget[2];
    private IRenderTarget _depth;
    private ITexture _sky;
    private readonly XxHash128 _hash = new();
    // Of what the last frame drawn to its end was sent, and the one being drawn.
    private UInt128 _sent;
    private UInt128 _beingSent;
    private uint _seed;
    private readonly DenoisedPicture _denoised;
    // How many frames the mean is of.
    private int _meanFrames;
    // Whether the frame being drawn added its paths to the mean, or drew the picture of what moves.
    private bool _isTraced;
    private bool _isMoving;

    public RayTracedView(IGraphicsDevice device)
    {
        _device = device;
        _denoised = ToDispose(new DenoisedPicture(device));
        _effect = ToDispose(new RayTracingEffect(device));
        _posing = ToDispose(new PosingEffect(device));
        _scene = ToDispose(RayTracingScene.New(device, "Scene for rays"));
    }

    /// <summary>How many frames the picture is the mean of, 1 while something moves; the one being drawn counts once
    /// <see cref="EndFrame"/> is called.</summary>
    public int Frames => _denoised.IsKept ? Math.Max(_meanFrames, 1) : _meanFrames;

    /// <summary>Adds a copy of a mesh to this frame's scene, in the camera's view or out of it.</summary>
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

    /// <summary>Draws the copies added over the target being drawn into, with their depth. Gives the draw calls made.
    /// </summary>
    /// <param name="palettes">The joints of the frame's skins.</param>
    /// <param name="paletteAddress">The same joints on the card.</param>
    /// <param name="camera">The camera the copies stand against.</param>
    /// <param name="lights">The view's lights on the card.</param>
    /// <param name="sentLights">The same lights, to tell when they change.</param>
    /// <param name="sky">The cube round the scene.</param>
    /// <param name="skyLight">What the cube's light is taken times.</param>
    /// <param name="skyFromWorld">From a direction in the world to one in the cube.</param>
    /// <param name="exposure">How many times brighter than it is the light is shown.</param>
    public int Draw(ReadOnlySpan<Matrix4x4F> palettes, ulong paletteAddress, Camera camera, in ViewLights lights,
        ReadOnlySpan<ClusterLight> sentLights, ITexture sky, Vector3F skyLight, in Matrix4x4F skyFromWorld,
        float exposure)
    {
        _isTraced = false;
        _isMoving = false;
        LetGoOfUnwanted();
        if (_copies.Count == 0)
        {
            _meanFrames = 0;
            _sent = default;
            _denoised.Forget();
            return 0;
        }

        var target = _device.CurrentRenderTarget;
        EnsureTargets(target.Width, target.Height);
        var canMove = _denoised.Prepare(target.Width, target.Height);
        _hash.Reset();
        _hash.Append(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_copies)));
        _hash.Append(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_meshes)));
        foreach (var posed in _posed.Values)
        {
            _hash.Append(MemoryMarshal.AsBytes(palettes.Slice((int)posed.FirstJoint, (int)posed.JointCount)));
        }

        _hash.Append(MemoryMarshal.AsBytes(sentLights));
        _hash.Append(MemoryMarshal.AsBytes<Matrix4x4F>([camera.ViewMatrix, camera.ViewProjectionMatrix, skyFromWorld]));
        _hash.Append(MemoryMarshal.AsBytes<Vector4F>([lights.ViewportRect, new Vector4F(skyLight, 0f)]));
        _beingSent = _hash.GetCurrentHashAsUInt128();
        var isChanged = _beingSent != _sent || !ReferenceEquals(sky, _sky);
        if (isChanged)
        {
            // Changed until a frame is drawn to its end.
            _sent = default;
            _sky = sky;
            _meanFrames = 0;
        }

        if (_meanFrames < MostFrames)
        {
            SetView(camera, lights);
            _effect.Sky.SetResource(sky);
            _effect.SkyLight.SetValue(skyLight);
            _effect.SkyFromWorld.SetValue(skyFromWorld);
            // They stand as they did in every other frame: a joint moved is a change.
            if (isChanged)
            {
                foreach (var posed in _posed.Values)
                {
                    posed.Pose(_posing, paletteAddress);
                }
            }

            SendCopies();
            // Each told only once it is done: one that failed leaves nothing to count.
            if (isChanged && canMove)
            {
                _denoised.Draw(_effect, _depth, CollectionsMarshal.AsSpan(_owners), CollectionsMarshal.AsSpan(_copies),
                    camera, exposure);
                _isMoving = true;
            }
            else
            {
                Trace();
                _isTraced = true;
            }
        }

        Show();
        return _isMoving ? 3 : _isTraced ? 2 : 1;
    }

    /// <summary>Counts the frame drawn: only now, as one broken off left nothing in the mean. Gives whether it was
    /// counted and one more would clear the picture further.</summary>
    public bool EndFrame()
    {
        if (!_isTraced && !_isMoving)
        {
            return false;
        }

        _meanFrames += _isTraced ? 1 : 0;
        _isTraced = false;
        _isMoving = false;
        _sent = _beingSent;
        _denoised.EndFrame();
        foreach (var posed in _posed.Values)
        {
            posed.HasPose = true;
        }

        return _meanFrames < MostFrames;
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

    /// <summary>Lets go of the picture and of the meshes posed for it once no frame in flight reads them: the view is
    /// drawn another way. Before a frame adds its copies only.</summary>
    public void LetGoOfPicture()
    {
        LetGoOfTargets();
        _denoised.LetGo();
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
            LetGoOfPicture();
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

    private void LetGoOfUnwanted()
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

    private void LetGoOfTargets()
    {
        _meanFrames = 0;
        _sent = default;
        _isTraced = false;
        _isMoving = false;
        _sky = null;
        foreach (var target in (ReadOnlySpan<IRenderTarget>)[_means[0], _means[1], _depth])
        {
            if (target is { IsDisposed: false })
            {
                _device.AddToDeferDisposeQueue(target);
            }
        }

        _means.AsSpan().Clear();
        _firstTargets.AsSpan().Clear();
        _depth = null;
    }

    private void SetView(Camera camera, in ViewLights lights)
    {
        var projection = camera.ProjectionMatrix;
        // Where the depth is 1 and 0, it being reversed; a projection with no far plane reaches as far as there is.
        var near = (projection.M44 - projection.M43) / (projection.M33 - projection.M34);
        var far = projection.M33 != 0f ? -projection.M43 / projection.M33 : float.MaxValue;
        _effect.ClipDepths.SetValue(new Vector2F(near, far));
        _effect.View.SetValue(camera.ViewMatrix);
        _effect.ViewProjection.SetValue(camera.ViewProjectionMatrix);
        _effect.WorldFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        _effect.InverseScale.SetValue(lights.InverseScale);
        _effect.ClusterW.SetValue(lights.ClusterW);
        _effect.ViewportRect.SetValue(lights.ViewportRect);
        _effect.Lights.SetValue(lights.Lights);
        _effect.LightCount.SetValue(lights.Count);
    }

    private void SendCopies()
    {
        // Before anything is uploaded: it goes ahead of the pass that traces it.
        _scene.Build(CollectionsMarshal.AsSpan(_places));
        _effect.RayScene.SetResource(_scene);
        _effect.Instances.SetValue(_device.UploadFrameData<MeshInstance>(CollectionsMarshal.AsSpan(_copies)));
        _effect.RayMeshes.SetValue(_device.UploadFrameData<RayMesh>(CollectionsMarshal.AsSpan(_meshes)));
        _effect.SampleType.SetResource(SamplerStates.AnisotropicRepeat);
        _effect.EnvironmentSampler.SetResource(SamplerStates.LinearClampToEdge);
        _effect.Seed.SetValue(_seed++);
    }

    // A path for every pixel, into the mean of those before.
    private void Trace()
    {
        var mean = _means[_meanFrames % 2];
        if (_meanFrames == 0)
        {
            _firstTargets[0] = mean;
            _firstTargets[1] = _depth;
            _device.DrawInto(_firstTargets, _effect.RayTracingFirstPass);
            return;
        }

        _effect.MeanFrames.SetValue((uint)_meanFrames);
        _effect.Mean.SetValue(IndexOf(_means[(_meanFrames + 1) % 2]));
        _device.DrawInto(new ReadOnlySpan<IRenderTarget>(in mean), _effect.RayTracingNextPass);
    }

    // How much of the mean of that many frames is shown over the clean picture of what moved: as much as it is the
    // nearer of the two to the exact one, and by some frame nothing else.
    private static float GetMeanShare(int frames)
    {
        // About as many as the denoiser's picture is as clean as.
        const float asCleanAs = 24f;
        const float alone = 512f;
        return frames / (frames + asCleanAs * Math.Max(0f, 1f - frames / alone));
    }

    // The picture over the target, as much of each pixel as it covers.
    private void Show()
    {
        var frames = _meanFrames + (_isTraced ? 1 : 0);
        var share = 1f;
        if (_isMoving || _denoised.IsKept)
        {
            _denoised.Show(_effect);
            share = _isMoving ? 0f : GetMeanShare(frames);
        }

        _effect.LinearColorSpace.SetValue(_device.CurrentRenderTarget.SupportsLinearColorSpace() ? 1u : 0u);
        _effect.MeanShare.SetValue(share);
        _effect.Mean.SetValue(IndexOf(_means[Math.Max(frames - 1, 0) % 2]));
        _effect.FirstDepth.SetValue(IndexOf(_depth));
        _device.DrawOverTarget(_effect.RayTracingShowPass, ColorBlendEquations.Premultiplied, givesDepth: true);
    }

    private uint IndexOf(IRenderTarget target) =>
        _device.MainDevice.DescriptorManager.TextureIndex(target.ResolveTexture);

    private void EnsureTargets(uint width, uint height)
    {
        if (_depth is { IsDisposed: false } && _depth.Width == width && _depth.Height == height)
        {
            return;
        }

        LetGoOfTargets();
        // Of whole floats: half of one adds nothing more to a mean of a thousand.
        for (var index = 0; index < _means.Length; index++)
        {
            _means[index] = _device.CreateRenderTarget(width, height, MSAALevel.None,
                PixelFormat.R32G32B32A32_SFLOAT, TextureUsage.Sampled, TextureLayout.ColorTarget, "Mean of paths");
        }

        _depth = _device.CreateRenderTarget(width, height, MSAALevel.None, PixelFormat.R32_SFLOAT,
            TextureUsage.Sampled, TextureLayout.ColorTarget, "Depth of paths");
    }
}
