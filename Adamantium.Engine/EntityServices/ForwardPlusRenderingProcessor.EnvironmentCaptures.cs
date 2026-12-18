using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Rendering;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using Adamantium.Vulkan.Core;
using Serilog;
using Texture = Adamantium.Graphics.Texture;

namespace Adamantium.Engine.EntityServices;

// The scene's environment captures: each taken into its cube, a face at a time, by the first view to need it anew, then
// read by every view's PBR surfaces inside its box.
public partial class ForwardPlusRenderingProcessor
{
    // The light round a normal changes slowly and is small; the reflections take the capture's own resolution.
    private const uint CaptureIrradianceWidth = 32;
    private const uint CaptureReflectionLevels = 6;

    /// <summary>The most environment captures a view is lit by: the smallest boxes of the scene.</summary>
    public const int MaxCaptures = 8;

    // The way each face of a cube file looks, in the engine's directions (-Y is up), the file's +X, -X, +Y, -Y, +Z, -Z:
    // ahead, and down its picture - which a camera takes as its up, its view's +y running down the picture.
    private static readonly Vector3<double>[] FaceAhead =
    [
        Vector3<double>.UnitX, -Vector3<double>.UnitX, -Vector3<double>.UnitY, Vector3<double>.UnitY,
        Vector3<double>.UnitZ, -Vector3<double>.UnitZ
    ];

    private static readonly Vector3<double>[] FaceDown =
    [
        Vector3<double>.UnitY, Vector3<double>.UnitY, Vector3<double>.UnitZ, -Vector3<double>.UnitZ,
        Vector3<double>.UnitY, Vector3<double>.UnitY
    ];

    private readonly List<EnvironmentCapture> capturesShown = [];
    private readonly List<EnvironmentCapture> capturesTaken = [];
    private readonly List<EnvironmentCapture> capturesGone = [];
    private readonly HashSet<EnvironmentCapture> capturesInScene = [];
    private readonly HashSet<EnvironmentCapture> capturesHeld = [];
    private readonly HashSet<EnvironmentCapture> capturesFailed = [];
    private readonly List<CaptureVolume> captureVolumes = [];
    private readonly List<EnvironmentCapture> captureFrames = [];
    private readonly IRenderTarget[] faceTargets = new IRenderTarget[1];
    private bool toldOfManyCaptures;
    private IRenderTarget captureFace;
    private IDepthStencilBuffer captureDepth;
    private Camera captureCamera;
    // A box a meter wide each way, outlined: a selected capture's box is drawn as it, sized and turned.
    private Mesh captureFrame;

    /// <summary>The color a selected environment capture's box is drawn in.</summary>
    public Vector3F CaptureColor { get; set; } = new(0.55f, 0.8f, 1f);

    // Every enabled capture of the scene that has no cube yet, or one taken before it moved or was asked for again: taken
    // now, before the view's own frame. One this view took that is no longer in its scene lets go of its cubes. Outside
    // rendering.
    private void TakeEnvironmentCaptures()
    {
        capturesTaken.Clear();
        capturesInScene.Clear();
        if (Scene is { } scene)
        {
            foreach (var capture in scene.Components.Of<EnvironmentCapture>())
            {
                capturesInScene.Add(capture);
                if (capture.IsEnabled && capture.Owner is { Visible: true } owner && IsStale(capture, PlaceOf(owner)))
                {
                    TakeOrTell(capture, PlaceOf(owner));
                }
            }
        }

        LetGoOfCapturesGone();
    }

    private void LetGoOfCapturesGone()
    {
        capturesGone.Clear();
        foreach (var capture in capturesHeld)
        {
            if (!capturesInScene.Contains(capture))
            {
                capturesGone.Add(capture);
            }
        }

        foreach (var capture in capturesGone)
        {
            capture.ReleaseCubes();
            capturesHeld.Remove(capture);
        }

        capturesFailed.IntersectWith(capturesInScene);
    }

    // A capture that fails to be taken is told, holds no cubes, and is not taken again until it moves or is asked for.
    private void TakeOrTell(EnvironmentCapture capture, WorldPosition place)
    {
        try
        {
            Take(capture, place);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "The environment capture on {Name} could not be taken", capture.Owner?.Name);
            capture.ReleaseCubes();
            capture.CapturedRequests = capture.CaptureRequests;
            capture.CapturedAt = place;
            capturesFailed.Add(capture);
        }
    }

    private WorldPosition PlaceOf(Entity entity) => new(entity.Transform.GetWorldMatrix(Window.Camera).TranslationVector);

    private bool IsStale(EnvironmentCapture capture, WorldPosition place)
    {
        var changed = capture.CapturedRequests != capture.CaptureRequests || capture.CapturedAt != place;
        if (!changed && capturesFailed.Contains(capture))
        {
            return false;
        }

        capturesFailed.Remove(capture);
        return changed || capture.Reflection is null or { IsDisposed: true } || capture.Irradiance is { IsDisposed: true }
               || capture.Snapshot is { IsDisposed: true } || capture.Timeline is { IsDisposed: true }
               || capture.Reflection.Width != SideOf(capture);
    }

    private static uint SideOf(EnvironmentCapture capture) => Math.Clamp(capture.Resolution, 4u, 4096u);

    // The six faces drawn from the capture's place into its snapshot, its levels made, then the light and reflection
    // cubes drawn from it; the frame signals the capture's timeline as it is submitted. The device is left as it was.
    private void Take(EnvironmentCapture capture, WorldPosition place)
    {
        var device = GraphicsDevice;
        var side = SideOf(capture);
        MakeCubes(capture, side);
        capturesHeld.Add(capture);
        EnsureCaptureFace(side);
        var camera = CaptureCameraAt(place, capture.Range);
        var targets = device.CurrentRenderTarget;
        var depth = device.CurrentDepthStencilBuffer;
        var viewports = device.CurrentViewports.ToArray();
        var scissors = device.CurrentScissors.ToArray();
        var samples = device.MSAALevel;
        var clearColor = device.ClearColor;
        var viewport = new Viewport { X = 0, Y = 0, Width = side, Height = side, MinDepth = 0, MaxDepth = 1 };
        capturing = true;
        try
        {
            faceTargets[0] = captureFace;
            device.SetRenderTargets(faceTargets);
            device.SetDepthBuffer(captureDepth);
            device.MSAALevel = MSAALevel.None;
            // Without a skybox, what no surface hides is the ambient light the scene's environment gives outside the box.
            device.ClearColor = background.Skybox != null ? backgroundColor : new Color(ambient);
            for (var face = 0; face < FaceAhead.Length; face++)
            {
                camera.SetFreeCamera(place, FaceAhead[face], FaceDown[face]);
                camera.Update(default);
                ActiveCamera = camera;
                PrepareView(camera, viewport);
                device.SetViewports(viewport);
                device.SetScissors(new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = side, Height = side } });
                device.TransitionToRenderTarget(captureFace);
                device.BeginRendering(device.CurrentCommandBuffer);
                try
                {
                    background.DrawSky(camera);
                    DrawView();
                }
                finally
                {
                    device.SuspendRendering();
                }

                device.CopyIntoLayer(captureFace, capture.Snapshot, (uint)face);
            }

            capture.Snapshot.FillMipmaps(device.CurrentCommandBuffer);
            background.DrawEnvironmentMap(capture.Snapshot, capture.Irradiance, capture.Reflection);
        }
        finally
        {
            capturing = false;
            faceTargets[0] = targets;
            device.SetRenderTargets(targets != null ? faceTargets : []);
            device.SetDepthBuffer(depth);
            device.MSAALevel = samples;
            device.ClearColor = clearColor;
            device.SetViewports(viewports);
            device.SetScissors(scissors);
        }

        capture.CapturedValue++;
        device.AddSignalSemaphore(capture.Timeline.Semaphore, capture.CapturedValue);
        capture.CapturedRequests = capture.CaptureRequests;
        capture.CapturedAt = place;
        capturesTaken.Add(capture);
    }

    // New cubes for the capture, on the device every view shares textures on: views on other queues may still read the
    // ones before, let go of once they are done. Its timeline is kept while its device lives.
    private void MakeCubes(EnvironmentCapture capture, uint side)
    {
        capture.RetireCubes();
        var home = GraphicsDevice.MainDevice.ResourceLoaderDevice ?? GraphicsDevice;
        var levels = (uint)Texture.CountMipLevels((int)side, (int)side, 1);
        capture.Snapshot = TextureCube.New(home, side, levels, Format.R16G16B16A16_SFLOAT, "Environment capture",
            ImageUsageFlagBits.TransferSrcBit | ImageUsageFlagBits.TransferDstBit);
        capture.Irradiance = TextureCube.New(home, CaptureIrradianceWidth, 1, Format.R16G16B16A16_SFLOAT,
            "Environment capture light");
        capture.Reflection = TextureCube.New(home, side, Math.Min(levels, CaptureReflectionLevels),
            Format.R16G16B16A16_SFLOAT, "Environment capture reflections");
        if (capture.Timeline is null or { IsDisposed: true })
        {
            capture.Timeline = new TimelineSemaphore(home, "Environment capture timeline");
            capture.CapturedValue = 0;
        }
    }

    // The face drawn into, and its depth, as large as the largest capture taken: a smaller one draws into its corner.
    private void EnsureCaptureFace(uint side)
    {
        if (captureFace is { IsDisposed: false } && captureFace.Width >= side)
        {
            return;
        }

        ReleaseCaptureFace();
        captureFace = GraphicsDevice.CreateRenderTarget(side, side, MSAALevel.None, Format.R16G16B16A16_SFLOAT,
            ImageUsageFlagBits.TransferSrcBit, ImageLayout.ColorAttachmentOptimal, "Environment capture face");
        captureDepth = GraphicsDevice.CreateDepthBuffer(side, side, DepthFormat.Depth32Stencil8X24, MSAALevel.None,
            name: "Environment capture depth");
    }

    // A camera of the processor's own, out of the world, square and a quarter turn wide, seeing as far as the capture's
    // range.
    private Camera CaptureCameraAt(WorldPosition place, float range)
    {
        if (captureCamera == null)
        {
            var entity = new CameraTemplate().BuildEntity(null, "Environment capture camera", place,
                Vector3<double>.ForwardLH, -Vector3<double>.Up, 1, 1, 0.05f, 10f);
            captureCamera = entity.GetComponent<Camera>();
            captureCamera.Fov = 90f;
        }

        captureCamera.Owner.Transform.Position = place;
        captureCamera.ZFar = Math.Max(range, 0.1f);
        captureCamera.ZNear = Math.Min(0.05f, captureCamera.ZFar / 100f);
        return captureCamera;
    }

    // The captures this view lies among, as the PBR shader reads them, the smaller boxes first; a capture drawn by a view
    // on another queue is waited for. None while a capture is being taken.
    private void SetCaptures(Camera camera)
    {
        capturesShown.Clear();
        captureVolumes.Clear();
        if (!capturing && Scene is { } scene)
        {
            foreach (var capture in scene.Components.Of<EnvironmentCapture>())
            {
                if (capture.IsEnabled && capture.Owner is { Visible: true } && capture.CapturedValue > 0
                    && capture.Reflection is { IsDisposed: false } && capture.Irradiance is { IsDisposed: false }
                    && capture.Timeline is { IsDisposed: false })
                {
                    capturesShown.Add(capture);
                }
            }

            capturesShown.Sort((a, b) => Volume(a).CompareTo(Volume(b)));
            // Told once each time there come to be more than a view takes.
            if (capturesShown.Count <= MaxCaptures)
            {
                toldOfManyCaptures = false;
            }
            else if (!toldOfManyCaptures)
            {
                toldOfManyCaptures = true;
                Log.Logger.Warning("The scene has {Count} environment captures; a view is lit by its {Most} smallest",
                    capturesShown.Count, MaxCaptures);
            }

            for (var i = 0; i < Math.Min(capturesShown.Count, MaxCaptures); i++)
            {
                var capture = capturesShown[i];
                Await(capture);
                captureVolumes.Add(VolumeOf(capture, camera));
                ViewEnvironment.SetCapture(i, capture.Irradiance, capture.Reflection);
            }
        }

        // The places no capture takes hold the skybox's cubes, never read.
        for (var i = captureVolumes.Count; i < MaxCaptures; i++)
        {
            ViewEnvironment.SetCapture(i, background.EnvironmentIrradiance, background.EnvironmentReflection);
        }

        var environment = ViewEnvironment;
        for (var i = 0; i < MaxCaptures; i++)
        {
            effect.CaptureIrradiance.SetResource(i, environment.CaptureIrradiance[i]);
            effect.CaptureReflection.SetResource(i, environment.CaptureReflection[i]);
        }

        var cameraToWorld = Matrix4x4F.Invert(camera.ViewMatrix);
        environment.CubeFromView = cameraToWorld * SceneBackgroundProcessor.CubeFromSky;
        environment.CaptureCount = (uint)captureVolumes.Count;
        environment.Captures = captureVolumes.Count > 0
            ? GraphicsDevice.UploadFrameData<CaptureVolume>(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(captureVolumes))
            : 0UL;
        effect.CubeFromView.SetValue(environment.CubeFromView);
        effect.CaptureCount.SetValue(environment.CaptureCount);
        effect.Captures.SetValue(environment.Captures);
    }

    private static float Volume(EnvironmentCapture capture) => capture.Size.X * capture.Size.Y * capture.Size.Z;

    // The frame waits for the capture's cubes when another view's frame drew them and the GPU has not finished them; one
    // this frame took itself, before its pass, it signals as it is submitted.
    private void Await(EnvironmentCapture capture)
    {
        var timeline = capture.Timeline.Semaphore;
        if (!capturesTaken.Contains(capture) && GraphicsDevice.TimelineValueOf(timeline) < capture.CapturedValue)
        {
            GraphicsDevice.AddWaitSemaphore(timeline, PipelineStageFlagBits2.FragmentShaderBit, capture.CapturedValue);
        }
    }

    // The capture against the camera: from view space into its box, turned with its entity and its parents, -1 to 1
    // across it; the way back out to its cubes' directions. Its place is taken from the camera's in double.
    private CaptureVolume VolumeOf(EnvironmentCapture capture, Camera camera)
    {
        var owner = capture.Owner;
        var turn = TurnOf(owner);
        var half = Vector3F.Max(capture.Size * 0.5f, new Vector3F(1e-3f));
        var center = (PlaceOf(owner) - camera.WorldPosition).As<float>();
        var boxFromView = Matrix4x4F.Invert(camera.ViewMatrix) * Matrix4x4.CreateTranslation(-center)
                          * Matrix4x4F.Transpose(turn) * Matrix4x4.CreateScale(1f / half.X, 1f / half.Y, 1f / half.Z);
        var cubeFromBox = Matrix4x4.CreateScale(half.X, half.Y, half.Z) * turn * SceneBackgroundProcessor.CubeFromSky;
        return new CaptureVolume
        {
            BoxFromView = boxFromView,
            CubeFromBox = cubeFromBox,
            HalfSizeBlend = new Vector4F(half, Math.Max(capture.BlendDistance, 0f)),
            ReflectionLevels = Math.Max(1u, capture.Reflection.Info.SubresourceRange.LevelCount)
        };
    }

    // By the device that made them, which may no longer be the processor's.
    // How an entity is turned in the world, through its parents: what its capture's box turns by. Scale does not.
    private static Matrix4x4F TurnOf(Entity entity)
    {
        var turn = Matrix4x4F.Identity;
        for (var each = entity; each != null; each = each.Owner)
        {
            turn *= each.Transform.GetRotationMatrixF();
        }

        return turn;
    }

    // A selected capture's box over the scene, in the capture's color: its size, turned with its entity, where it stands
    // against the camera.
    private void DrawCaptureFrame(EnvironmentCapture capture)
    {
        captureFrame ??= Shapes.Cube.GenerateGeometry(GeometryType.Outlined, 1, 1, 1, 1);
        var place = capture.Owner.Transform.GetMetadata(ActiveCamera).WorldMatrixF.TranslationVector;
        var world = Matrix4x4.CreateScale(capture.Size) * TurnOf(capture.Owner) * Matrix4x4.CreateTranslation(place);
        basicEffect.Wvp.SetValue(world * ActiveCamera.ViewProjectionMatrix);
        basicEffect.MeshColor.SetValue(GraphicsDevice.CurrentRenderTarget.ToTargetColorSpace(CaptureColor));
        basicEffect.BasicColoredPass.Apply();
        geometryCache.GetOrCreate(captureFrame, typeof(MeshVertex)).Draw(GraphicsDevice, RenderState.Default);
    }

    private void ReleaseCaptures()
    {
        foreach (var capture in capturesHeld)
        {
            capture.ReleaseCubes();
        }

        capturesHeld.Clear();
        capturesFailed.Clear();
        ReleaseCaptureFace();
    }

    private void ReleaseCaptureFace()
    {
        if (captureFace is IDisposable face && !captureFace.IsDisposed)
        {
            captureFace.GraphicsDevice.AddToDeferDisposeQueue(face);
        }

        if (captureDepth is IDisposable depth && !captureDepth.IsDisposed)
        {
            captureDepth.GraphicsDevice.AddToDeferDisposeQueue(depth);
        }

        captureFace = null;
        captureDepth = null;
    }
}
