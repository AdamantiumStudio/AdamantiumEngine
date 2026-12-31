using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;

namespace Adamantium.Engine.Rendering;

/// <summary>What a view's scene is drawn into with one sample a pixel, and the picture its frames are gathered into:
/// each is drawn shifted by another part of a pixel and laid over those before it, looked up where they showed the
/// same. The picture may have more pixels than the scene is drawn with: the shifts fill them.</summary>
/// <param name="device">The device it is drawn on.</param>
internal sealed class FrameSmoothing(IGraphicsDevice device)
{
    // How many places of a pixel of the picture are gone through.
    private const uint PlacesAPixel = 8;
    // How many times they are gone through till the picture stands.
    private const int GoesToSettle = 4;
    // As many frames as are counted: past it each takes its least share.
    private const uint MostCounted = 64;

    private readonly SmoothingEffect _effect = new(device);
    private readonly MotionHistory _motions = new();
    private readonly List<Entity> _owners = [];
    private readonly List<MeshInstance> _copies = [];
    // Each frame reads the picture before from one and writes its own into the other.
    private readonly IRenderTarget[] _pictures = new IRenderTarget[2];
    // The frame's, and that of the one before.
    private readonly IRenderTarget[] _ownMotions = new IRenderTarget[2];
    private IRenderTarget _traces;
    private IDepthStencilBuffer _depth;
    // With fewer pixels than the picture has: the scene's light, and its depth as large as the picture.
    private IRenderTarget _light;
    private IDepthStencilBuffer _pictureDepth;
    private Size<uint> _pictureSize;
    private uint _places = PlacesAPixel;
    // The scene's depth in the frame, and in the one before.
    private readonly DepthStencilBuffer[] _depthsRead = new DepthStencilBuffer[2];
    private DepthFormat _depthFormat;
    private PixelFormat _lightFormat;
    private ColorWriteMask _channels;
    private Camera _camera;
    private Scene _scene;
    private Vector2F _shift;
    private WorldPosition _previousEye;
    // What stands still for the view stands on it: null for the world itself.
    private Entity _ground;
    private Entity _previousGround;
    private WorldPose _groundPose;
    private WorldPose _previousGroundPose;
    private uint _gathered;
    private bool _hasMotion;
    private bool _hadMotion;

    /// <summary>The depth the scene is drawn into.</summary>
    public IDepthStencilBuffer Depth => _depth;

    /// <summary>Whether the scene is being drawn into it.</summary>
    public bool IsDrawnInto { get; private set; }

    /// <summary>Whether there is a picture of the frames before to look up.</summary>
    public bool HasPicture { get; private set; }

    /// <summary>Whether the frame, not gathered yet, is seen otherwise than the one before, or is the first.</summary>
    public bool IsSeenAnew => !HasPicture || ViewProjection != PreviousViewProjection
                              || _camera.WorldPosition != _previousEye;

    /// <summary>The number of the frame, going round.</summary>
    public uint Frame { get; private set; }

    /// <summary>How many frames the picture is gathered from till it changes no more to the eye: the more, the fewer
    /// pixels the scene has.</summary>
    public int FramesToSettle => (int)_places * GoesToSettle;

    /// <summary>How the frame is seen, with no shift.</summary>
    public Matrix4x4F ViewProjection { get; private set; }

    /// <summary>How the frame before was seen, with no shift.</summary>
    public Matrix4x4F PreviousViewProjection { get; private set; }

    /// <summary>Where the copies taken were in the frame before, from its eye.</summary>
    public ReadOnlySpan<Matrix4x4F> PreviousWorlds => _motions.PreviousWorlds;

    /// <summary>Makes it the size of a view's scene, and its picture of the view's frame; what it held is forgotten
    /// when either changes, or <paramref name="lightFormat"/>, the format the scene is drawn in.</summary>
    public void Fit(Size<uint> scene, Size<uint> picture, DepthFormat depthFormat, PixelFormat lightFormat)
    {
        var (width, height) = (scene.Width, scene.Height);
        if (_depth != null && _depth.Width == width && _depth.Height == height && _depthFormat == depthFormat
            && _pictureSize == picture && _lightFormat == lightFormat)
        {
            return;
        }

        LetGoOfTargets();
        _depthFormat = depthFormat;
        _lightFormat = lightFormat;
        _pictureSize = picture;
        // As many more as the picture has pixels for each of the scene's.
        _places = (uint)Math.Ceiling((double)PlacesAPixel * picture.Width * picture.Height / (width * (double)height));
        Frame = 0;
        _depth = device.CreateDepthBuffer(width, height, depthFormat, MSAALevel.None, name: "Scene of one sample");
        for (var i = 0; i < _depthsRead.Length; i++)
        {
            _depthsRead[i] = DepthStencilBuffer.NewReadable(device, width, height, _depth.SurfaceFormat,
                "Scene of one sample, read");
        }

        if (scene != picture)
        {
            _light = device.CreateRenderTarget(scene.Width, scene.Height, MSAALevel.None, lightFormat,
                TextureUsage.Sampled, TextureLayout.ColorTarget, "Scene light of fewer pixels");
            _pictureDepth = device.CreateDepthBuffer(picture.Width, picture.Height, depthFormat, MSAALevel.None,
                name: "Depth under the picture");
        }
    }

    /// <summary>Shifts what <paramref name="camera"/> sees by the frame's part of a pixel, till <see cref="End"/>.
    /// <paramref name="ground"/> is what the view goes along with where that moves; null for the world.</summary>
    public void Shift(Camera camera, Entity ground)
    {
        MakePictures();
        var scene = camera.Owner?.Scene;
        if (!ReferenceEquals(camera, _camera) || !ReferenceEquals(scene, _scene))
        {
            Forget();
            (_camera, _scene) = (camera, scene);
        }

        _ground = ground;
        _groundPose = ground?.Transform.GetWorldPose() ?? WorldPose.Identity;

        camera.ClipShift = Vector2F.Zero;
        ViewProjection = camera.ViewProjectionMatrix;
        var place = PixelPlaces.Of(Frame % _places);
        _shift = new Vector2F(place.X * 2 / _depth.Width, place.Y * 2 / _depth.Height);
        camera.ClipShift = _shift;
    }

    /// <summary>Forgets the frames drawn before.</summary>
    public void Forget()
    {
        HasPicture = false;
        _gathered = 0;
        _camera = null;
        _scene = null;
        _ground = null;
        _previousGround = null;
        _motions.Forget();
        _hadMotion = false;
    }

    /// <summary>What the scene is drawn into: <paramref name="light"/>, or a target of its own when it has fewer
    /// pixels.</summary>
    public IRenderTarget LightFor(IRenderTarget light) => _light ?? light;

    /// <summary>Has the scene drawn into <paramref name="light"/>, cleared to nothing, in place of the frame.</summary>
    public void Begin(IRenderTarget light, Viewport<float> viewport, Rectangle<int> scissor)
    {
        _hasMotion = false;
        _channels = device.ColorComponentFlags;
        device.BeginRendering(new RenderingDescription
        {
            Colors = new ReadOnlySpan<IRenderTarget>(in light), ColorLoad = LoadAction.Clear,
            ClearColor = Colors.Transparent, Depth = _depth, DepthLoad = LoadAction.Clear
        });
        IsDrawnInto = true;
        device.ColorComponentFlags = ColorWriteMask.All;
        device.SetViewports(viewport);
        device.SetScissors(scissor);
    }

    /// <summary>Back to the frame, the scene's light and depth left to be read.</summary>
    public void End(Camera camera)
    {
        IsDrawnInto = false;
        camera.ClipShift = Vector2F.Zero;
        try
        {
            device.SuspendRendering();
            device.CopyDepthBuffer(_depthsRead[Frame % 2]);
        }
        finally
        {
            device.EndRendering();
            device.ColorComponentFlags = _channels;
        }

        _effect.SceneDepth.SetResource(_depthsRead[Frame % 2].DepthTexture);
        _effect.PictureSize.SetValue(new Vector2F(_pictureSize.Width, _pictureSize.Height));
    }

    /// <summary>Takes the copies of <paramref name="group"/>, after those taken before it.</summary>
    public void TakeCopies(MeshDrawGroup group)
    {
        _owners.AddRange(group.Owners);
        _copies.AddRange(group.Instances);
    }

    /// <summary>Finds where the copies taken were in the frame before. False when none of them moved by
    /// itself, nor in the frame before, all were there in it, and all will be in the next.</summary>
    public bool FindMotion(Camera camera)
    {
        _motions.Take(CollectionsMarshal.AsSpan(_owners), CollectionsMarshal.AsSpan(_copies), camera,
            BackToPrevious().As<float>());
        var count = _copies.Count;
        _owners.Clear();
        _copies.Clear();
        return HasPicture && count > 0 && _motions.IsAnyMoved(0, count);
    }

    /// <summary>How <paramref name="camera"/> saw the frame and the one before.</summary>
    public ViewMotion MotionOf(Camera camera) => !IsGroundKnown
        ? new(ViewProjection, PreviousViewProjection, camera.WorldPosition.OffsetFrom(_previousEye).As<float>())
        : new(ViewProjection, (BackToPrevious() * PreviousViewProjection.As<double>()).As<float>(), Vector3F.Zero);

    /// <summary>How each of the copies taken went, in their order.</summary>
    public ReadOnlySpan<float> Moves => _motions.Moves;

    /// <summary>Whether any of so many copies taken moved by itself, or did in the frame before,
    /// or was not there.</summary>
    public bool IsAnyMoved(int first, int count) => _motions.IsAnyMoved(first, count);

    /// <summary>Has the motion of the copies drawn, over the scene's depth, until the rendering is ended.</summary>
    public void BeginMotion(Viewport<float> viewport, Rectangle<int> scissor)
    {
        _hasMotion = true;
        device.BeginRendering(new RenderingDescription
        {
            Colors = new ReadOnlySpan<IRenderTarget>(in _ownMotions[Frame % 2]), ColorLoad = LoadAction.Clear,
            ClearColor = Colors.Transparent, Depth = _depth, DepthLoad = LoadAction.Load
        });
        device.SetViewports(viewport);
        device.SetScissors(scissor);
    }

    /// <summary>Lays the frame, <paramref name="light"/>, over those before it.</summary>
    /// <param name="light">The frame.</param>
    /// <param name="brightness">How many times brighter than it is the light is shown.</param>
    public void Gather(IRenderTarget light, float brightness)
    {
        var eye = _camera.WorldPosition;
        var before = HasPicture ? PreviousViewProjection : ViewProjection;
        var fromClip = Matrix4x4<double>.Invert(ViewProjection.As<double>());
        _effect.PreviousFromClip.SetValue((fromClip * BackToPrevious() * before.As<double>()).As<float>());
        _effect.PreviousSkyFromClip.SetValue((fromClip * BackInWorld() * before.As<double>()).As<float>());
        _effect.EdgeSampler.SetResource(SamplerStates.LinearClampToEdge);
        _effect.PreviousDepth.SetResource(_depthsRead[(HasPicture ? Frame + 1 : Frame) % 2].DepthTexture);
        _effect.SceneLight.SetValue(IndexOf(light));
        _effect.OwnMotion.SetValue(_hasMotion ? IndexOf(_ownMotions[Frame % 2]) : 0u);
        _effect.HasOwnMotion.SetValue(_hasMotion ? 1u : 0u);
        _effect.PreviousOwnMotion.SetValue(_hadMotion ? IndexOf(_ownMotions[(Frame + 1) % 2]) : 0u);
        _effect.HadOwnMotion.SetValue(_hadMotion ? 1u : 0u);
        _effect.History.SetValue(HasPicture ? IndexOf(_pictures[(Frame + 1) % 2]) : 0u);
        _effect.HasHistory.SetValue(HasPicture ? 1u : 0u);
        _effect.GatheredFrames.SetValue(_gathered);
        _effect.ClipShift.SetValue(_shift);
        _effect.Brightness.SetValue(brightness);
        if (HasPicture)
        {
            device.DrawInto(new ReadOnlySpan<IRenderTarget>(in _traces), _effect.SmoothingTracePass);
            _effect.Traces.SetValue(IndexOf(_traces));
        }

        device.DrawInto(new ReadOnlySpan<IRenderTarget>(in _pictures[Frame % 2]), _effect.SmoothingGatherPass);
        _effect.History.SetValue(IndexOf(_pictures[Frame % 2]));
        HasPicture = true;
        _gathered = Math.Min(_gathered + 1, MostCounted);
        _previousEye = eye;
        (_previousGround, _previousGroundPose) = (_ground, _groundPose);
        _hadMotion = _hasMotion;
        PreviousViewProjection = ViewProjection;
        _motions.Keep();
        // Round at a number of whole goes through the places, and of both pictures.
        Frame = (Frame + 1) % (_places * 8);
    }

    /// <summary>The picture gathered into <paramref name="light"/>, in place of the frame, and what
    /// <paramref name="draw"/> draws over it, tested against the scene's depth.</summary>
    public void DrawOver(IRenderTarget light, Viewport<float> viewport, Rectangle<int> scissor, Action draw)
    {
        var channels = device.ColorComponentFlags;
        device.BeginRendering(new RenderingDescription
        {
            Colors = new ReadOnlySpan<IRenderTarget>(in light), ColorLoad = LoadAction.DontCare,
            Depth = _pictureDepth ?? _depth,
            DepthLoad = _pictureDepth == null ? LoadAction.Load : LoadAction.Clear
        });
        try
        {
            device.ColorComponentFlags = ColorWriteMask.All;
            device.SetViewports(viewport);
            device.SetScissors(scissor);
            device.DrawOverTarget(_effect.SmoothingSharpenPass, ColorBlendEquations.Opaque);
            if (_pictureDepth != null)
            {
                GiveDepth();
            }

            draw();
        }
        finally
        {
            device.ColorComponentFlags = channels;
            device.EndRendering();
        }
    }

    /// <summary>Gives the frame drawn into the scene's depth, and none of its color.</summary>
    public void GiveDepth()
    {
        var channels = device.ColorComponentFlags;
        device.ColorComponentFlags = ColorWriteMask.None;
        device.DrawOverTarget(_effect.SmoothingDepthPass, ColorBlendEquations.Opaque, givesDepth: true);
        device.ColorComponentFlags = channels;
    }

    /// <summary>Lets go of all it made, once no frame in flight reads it.</summary>
    public void LetGo()
    {
        LetGoOfTargets();
        device.AddToDeferDisposeQueue(_effect);
    }

    // Come to anew, where it was in the frame before is not known: for one frame it is taken to stand.
    private bool IsGroundKnown => _ground != null && ReferenceEquals(_ground, _previousGround);

    // From the eye of the frame to that of the one before, for what stands on the ground: it was where that was then.
    private Matrix4x4<double> BackToPrevious() => HasPicture && IsGroundKnown
        ? Matrix4x4<double>.Invert(_groundPose.RelativeTo(_camera.WorldPosition))
          * _previousGroundPose.RelativeTo(_previousEye)
        : BackInWorld();

    // The same for what stands in the world.
    private Matrix4x4<double> BackInWorld() => HasPicture
        ? Matrix4x4.CreateTranslation<double>(_camera.WorldPosition.OffsetFrom(_previousEye).As<double>())
        : Matrix4x4<double>.Identity;

    private void MakePictures()
    {
        for (var i = 0; i < _pictures.Length; i++)
        {
            _pictures[i] ??= NewTarget(_pictureSize, "Gathered frames");
        }

        var scene = new Size<uint>(_depth.Width, _depth.Height);
        for (var i = 0; i < _ownMotions.Length; i++)
        {
            _ownMotions[i] ??= NewTarget(scene, "Own motion");
        }

        _traces ??= NewTarget(scene, "Where each pixel was");
    }

    private IRenderTarget NewTarget(Size<uint> size, string name) => device.CreateRenderTarget(size.Width, size.Height,
        MSAALevel.None, PixelFormat.R16G16B16A16_SFLOAT, TextureUsage.Sampled, TextureLayout.ColorTarget, name);

    private void LetGoOfTargets()
    {
        Forget();
        Retire(_pictures[0]);
        Retire(_pictures[1]);
        _pictures.AsSpan().Clear();
        Retire(_ownMotions[0]);
        Retire(_ownMotions[1]);
        _ownMotions.AsSpan().Clear();
        Retire(_traces);
        _traces = null;
        Retire(_light);
        _light = null;
        Retire(_pictureDepth);
        _pictureDepth = null;
        Retire(_depth);
        _depth = null;
        Retire(_depthsRead[0]);
        Retire(_depthsRead[1]);
        _depthsRead.AsSpan().Clear();
    }

    private void Retire(IDisposable resource)
    {
        if (resource != null)
        {
            device.AddToDeferDisposeQueue(resource);
        }
    }

    private uint IndexOf(IRenderTarget target) => device.MainDevice.DescriptorManager.TextureIndex(target);
}
