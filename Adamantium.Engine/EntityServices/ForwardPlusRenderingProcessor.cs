using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Managers;
using Adamantium.Engine.Rendering;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Serilog;
using Buffer = Adamantium.Graphics.Buffer;
using GraphicsDevice = Adamantium.Graphics.GraphicsDevice;
using HdrRenderTarget = Adamantium.Graphics.HdrRenderTarget;
using Texture = Adamantium.Graphics.Texture;

namespace Adamantium.Engine.EntityServices;

/// <summary>
/// Draws the scene lit by its lights, clustered: before the frame a compute pass lists the point and spot lights that
/// reach each cluster of the view, and a pixel is shaded with its own cluster's list only. Directional lights reach
/// every pixel. The lights are the universe's <see cref="LightManager"/>'s, which has to be among its satellites.
/// </summary>
public partial class ForwardPlusRenderingProcessor : RenderingProcessor
{
    private const uint ClusterSlices = 24;
    private const uint ClusterCount = 16 * 9 * ClusterSlices;
    private const uint MaxLightsPerCluster = 128;
    // How much nearer a collider's lines are drawn, as a share of their distance: two centimetres at ten metres.
    private const float ColliderTowardEye = 0.002f;
    // How bright a collider's hidden lines are drawn, as a share of its color.
    private const float HiddenLineShare = 0.4f;
    // How many of its broadest bumps a ground's finer relief repeats after, along each axis: the shaders' DetailCells.
    private const int GroundDetailCells = 256;

    // A collider's lines drawn through whatever hides them, leaving the depth as it was.
    private static readonly RenderState HiddenLines = new(false, CullModeFlagBits.None, false, false, null);

    private static readonly BufferUsageFlags StorageUsage =
        BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress;

    // The opaque groups nearest first; as near, in the order they were met. After them those that leave the depth as it
    // is or draw whatever it is, in that order too: theirs decides what is seen.
    private static readonly Comparison<MeshDrawGroup> NearerFirst = (one, other) =>
    {
        var sorted = one.Key is { DepthTest: true, DepthWrite: true };
        if (sorted != other.Key is { DepthTest: true, DepthWrite: true })
            return sorted ? -1 : 1;

        if (!sorted)
            return one.Met.CompareTo(other.Met);

        var nearer = one.NearestSquared.CompareTo(other.NearestSquared);
        return nearer != 0 ? nearer : one.Met.CompareTo(other.Met);
    };

    private readonly ClusterLight[] frameLights = new ClusterLight[MaxLights];
    private Buffer[] clusterCounts = [];
    private Buffer[] clusterLists = [];
    private ForwardPlusEffect effect;
    private ToneMapEffect toneMapEffect;
    private HdrRenderTarget sceneLight;
    private bool sceneLightEntered;
    private readonly Stack<WalkStep> walk = new();
    private BasicEffect basicEffect;
    private MeshGeometryCache geometryCache;
    private bool prepared;
    // The device the world's scene-light drawings were last readied on: told to let go of it when the drawing on it ends.
    private IGraphicsDevice sceneLightDrawnOn;
    private readonly Dictionary<MeshDrawKey, MeshDrawGroup> groups = new();
    private readonly List<MeshDrawGroup> groupsDrawn = [];
    private readonly Stack<MeshDrawGroup> spareGroups = new();
    private readonly List<MeshDrawGroup> weightedGroups = [];
    private IRenderTarget weightedSums;
    private IRenderTarget weightedCoverage;
    private readonly IRenderTarget[] weightedTargets = new IRenderTarget[2];
    private readonly IRenderTarget[] sceneLightTarget = new IRenderTarget[1];
    private RenderingService attachedTo;
    private SceneBackgroundProcessor background;
    private FrameOverlayProcessor overlay;
    private bool highDynamicRange;
    private bool capturing;
    private float exposure;
    private float glow;
    private float glowShare;

    // The weighted sums add up; the coverage is laid over what the layers before covered.
    private static readonly ColorBlendEquationEXT[] WeightedBlends =
        [ColorBlendEquations.Sum, ColorBlendEquations.Premultiplied];

    private readonly Dictionary<(Skeleton Skeleton, Matrix4x4F Mesh), (uint First, uint Count)> framePalettes = new();
    private MeshInstance[] instances = new MeshInstance[256];
    private Matrix4x4F[] palettes = [];
    private int paletteMatrices;
    // The grounds' colorings the frame's copies read, each once.
    private readonly Dictionary<GroundColoring, uint> frameColorings = new(ReferenceEqualityComparer.Instance);
    private readonly List<GroundColoringData> colorings = [];
    // The air the sunlight of the view goes through.
    private readonly List<SunlightAir> sunlightAirs = [];
    private readonly List<MeshWire> wires = [];
    private readonly List<MeshWire> wiresOverBlended = [];
    private readonly List<(Entity Entity, Collider Collider)> colliders = [];
    private long trianglesCounted;
    private long trianglesInScene;
    private SceneIndex sceneIndex;
    private WorldPosition cameraPosition;

    /// <summary>The most lights one frame takes, directional ones included; the rest are left out.</summary>
    public const int MaxLights = 1024;

    /// <summary>What the scene is drawn over: black by default, so only the lights show the surfaces.</summary>
    public Color ClearColor { get; set; } = Colors.Black;

    /// <summary>The light every surface gets whatever the lights in the scene.</summary>
    public Vector3F Ambient { get; set; } = new(0.08f, 0.08f, 0.1f);

    /// <summary>The color of a surface that has neither a texture nor a diffuse color.</summary>
    public Vector3F UntexturedColor { get; set; } = new(0.75f, 0.75f, 0.75f);

    /// <summary>How far from the camera the clusters reach; a point or spot light beyond it lights nothing.</summary>
    public float ClusterFar { get; set; } = 500f;

    /// <summary>The lights of the last frame, directional ones included.</summary>
    public int LightCount { get; private set; }

    /// <summary>The triangles of the meshes the last frame drew, those outside the view left out.</summary>
    public long TrianglesDrawn { get; private set; }

    /// <summary>The triangles of every mesh the last frame would draw were it all in view: what
    /// <see cref="TrianglesDrawn"/> is out of.</summary>
    public long TrianglesInScene { get; private set; }

    /// <summary>The draw calls the last frame made for the meshes, their wireframes and colliders: copies of a mesh that
    /// share its pass, texture and state go in one.</summary>
    public int DrawCalls { get; private set; }

    /// <summary>How the whole view draws meshes: shaded, as wireframes, or both.</summary>
    public ViewDisplay Display { get; set; }

    /// <summary>Whether an entity's <see cref="EditorDisplay"/> - set for its subtree - changes how it is drawn, as in an
    /// editor; a game leaves it off and draws the scene as it is.</summary>
    public bool FollowsEditorDisplay { get; set; }

    /// <summary>Whether every collider is drawn over what it holds, as each one's own
    /// <see cref="Collider.DisplayCollider"/> draws it.</summary>
    public bool ShowColliders { get; set; }

    /// <summary>Whether the colliders of what is selected in its scene, and of all under it, are drawn - as an editor
    /// shows the selected entity's collider; a model's root shows its parts' - and the boxes of the environment captures
    /// among them.</summary>
    public bool ShowsSelectedColliders { get; set; }

    /// <summary>The color colliders are drawn in.</summary>
    public Vector3F ColliderColor { get; set; } = new(0.57f, 0.96f, 0.55f);

    /// <summary>The color wireframes are drawn in.</summary>
    public Vector3F WireColor { get; set; } = new(0.55f, 0.65f, 0.8f);

    /// <summary>Whether a mesh is shaded and whether its wireframe is drawn, the view drawn as <paramref name="view"/>
    /// and the entity set to <paramref name="entity"/>: anything but <see cref="EntityDisplay.AsView"/> or
    /// <see cref="EntityDisplay.Inherited"/> takes the view's place, either way.</summary>
    public static (bool Shaded, bool Wired) Drawn(ViewDisplay view, EntityDisplay entity)
    {
        return entity switch
        {
            EntityDisplay.Shaded => (true, false),
            EntityDisplay.Wireframe => (false, true),
            EntityDisplay.ShadedWireframe => (true, true),
            EntityDisplay.Collider => (false, false),
            _ => (view != ViewDisplay.Wireframe, view != ViewDisplay.Shaded),
        };
    }

    protected override void CreateDeviceResources()
    {
        ReleaseDeviceResources();
        basicEffect = new BasicEffect(GraphicsDevice);
        // The lines are opaque: their alpha is how much of the frame they cover, which a high dynamic range frame is laid
        // over the output by.
        basicEffect.Transparency.SetValue(1f);
        effect = new ForwardPlusEffect(GraphicsDevice);
        toneMapEffect = new ToneMapEffect(GraphicsDevice);
        geometryCache = new MeshGeometryCache(GraphicsDevice);

        var frames = (int)Math.Max(1u, GraphicsDevice.MaxFramesInFlight);
        clusterCounts = new Buffer[frames];
        clusterLists = new Buffer[frames];
        for (int i = 0; i < frames; i++)
        {
            clusterCounts[i] = Buffer.New(GraphicsDevice, ClusterCount * sizeof(uint), StorageUsage);
            clusterLists[i] = Buffer.New(GraphicsDevice, ClusterCount * MaxLightsPerCluster * sizeof(uint), StorageUsage);
        }

        base.CreateDeviceResources();
    }

    protected override void OnAttached()
    {
        base.OnAttached();
        attachedTo = AssociatedService;
        background = new SceneBackgroundProcessor(this);
        attachedTo.AttachProcessor(background);
        overlay = new FrameOverlayProcessor(this);
        attachedTo.AttachProcessor(overlay);
    }

    protected override void OnDetached()
    {
        attachedTo?.DetachProcessor(background);
        attachedTo?.DetachProcessor(overlay);
        background = null;
        overlay = null;
        attachedTo = null;
        ReleaseDeviceResources();
        base.OnDetached();
    }

    public override void PreRender()
    {
        prepared = false;
        GraphicsDevice.ClearColor = ClearColor;
        var camera = Window.Camera;
        if (camera == null || effect == null)
        {
            return;
        }

        // Held for the frame: whether it is drawn into a high dynamic range target is decided once, here.
        var environment = Scene?.Environment;
        highDynamicRange = environment?.HighDynamicRange == true;
        exposure = environment?.Exposure ?? 0;
        glow = environment?.Glow ?? 0;
        // Readied first: the captures draw them too.
        PrepareSceneLightDrawings(camera);
        TakeEnvironmentCaptures();
        // After the captures, which draw into depth of their own.
        ReadySceneDepthForDrawings();
        LightCount = PrepareView(camera, Window.Viewport);
        prepared = true;
    }

    // What the world's services draw into the scene's light readied before the drawing begins; one that fails is said in
    // the log and the rest still ready theirs.
    private void PrepareSceneLightDrawings(Camera camera)
    {
        var drawings = EntityWorld.GetServices<ISceneLightDrawing>();
        if (drawings.Length > 0)
        {
            sceneLightDrawnOn = GraphicsDevice;
        }

        foreach (var drawing in drawings)
        {
            try
            {
                drawing.PrepareSceneLight(GraphicsDevice, camera, Scene);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "Readying {Drawing} for the scene's light failed", drawing.GetType().Name);
            }
        }
    }

    // The lights of the view seen through camera over viewport, listed for each of its clusters by the compute pass, and
    // the environment it is lit by; gives how many lights it has. Outside rendering.
    private int PrepareView(Camera camera, Viewport viewport)
    {
        var frame = (int)(GraphicsDevice.CurrentFrame % (uint)clusterCounts.Length);
        var count = CollectLights(camera, out var directional);
        var lights = GraphicsDevice.UploadFrameData<ClusterLight>(frameLights.AsSpan(0, count));
        SetFrameParameters(camera, viewport, frame, directional, count, lights);
        SetEnvironment(camera);

        var device = (GraphicsDevice)GraphicsDevice;
        // A view drawn before it this frame - a capture's face - has read the lists the pass writes anew.
        device.BufferBarrier(clusterCounts[frame],
            PipelineStageFlagBits2.FragmentShaderBit, AccessFlagBits2.ShaderReadBit,
            PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit);
        device.BufferBarrier(clusterLists[frame],
            PipelineStageFlagBits2.FragmentShaderBit, AccessFlagBits2.ShaderReadBit,
            PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit);
        effect.ForwardPlusAssignLightsPass.Apply();
        device.Dispatch((ClusterCount + 63) / 64);
        device.BufferBarrier(clusterCounts[frame],
            PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit,
            PipelineStageFlagBits2.FragmentShaderBit, AccessFlagBits2.ShaderReadBit);
        device.BufferBarrier(clusterLists[frame],
            PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit,
            PipelineStageFlagBits2.FragmentShaderBit, AccessFlagBits2.ShaderReadBit);
        return count;
    }

    public override void Draw(AppTime appTime)
    {
        try
        {
            DrawScene();
        }
        finally
        {
            // Entered by the skybox before the grid, left after the scene: whatever the scene drew.
            LeaveSceneLight();
        }
    }

    private void DrawScene()
    {
        geometryCache?.ReleaseUnused();
        ActiveCamera = Window.Camera;
        if (ActiveCamera == null || !prepared)
        {
            return;
        }

        DrawView();
        TrianglesDrawn = trianglesCounted;
        TrianglesInScene = trianglesInScene;
    }

    // The scene's meshes as ActiveCamera sees them, into the target being drawn; while capturing, only what the scene is
    // - no wires, colliders or see-through surfaces - and nothing counted.
    private void DrawView()
    {
        effect.View.SetValue(ActiveCamera.ViewMatrix);
        effect.ViewProjection.SetValue(ActiveCamera.ViewProjectionMatrix);
        effect.LinearColorSpace.SetValue(GraphicsDevice.CurrentRenderTarget.SupportsLinearColorSpace() ? 1u : 0u);
        trianglesCounted = 0;
        trianglesInScene = 0;
        sceneIndex = Scene?.Index;
        cameraPosition = ActiveCamera.WorldPosition;
        try
        {
            foreach (var entity in Entities)
            {
                OnDraw(entity);
            }

            var paletteAddress = GraphicsDevice.UploadFrameData<Matrix4x4F>(palettes.AsSpan(0, paletteMatrices));
            var calls = groupsDrawn.Count + wires.Count + wiresOverBlended.Count + colliders.Count + captureFrames.Count;
            // The opaque nearest first: the depth test then turns away every pixel they hide before it is shaded - a far
            // hill behind a near one costs nothing. The see-through layers are weighted, in any order.
            SortNearestFirst(groupsDrawn);
            UploadInstances(paletteAddress);
            DrawGroups(groupsDrawn);
            // The surfaces' depth alone, without the lines: water read as meeting a wire would fade along it.
            var depth = CopySceneDepthForDrawings();
            // The lines go with the opaque surfaces: what is see-through over them dims them as it does those. A
            // see-through surface's own wire goes over it.
            DrawLines(paletteAddress);
            calls += DrawSceneLightDrawings(depth);
            calls += DrawSeeThrough();
            DrawWires(wiresOverBlended, paletteAddress);
            if (!capturing)
            {
                DrawCalls = calls;
            }
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Drawing the scene's meshes failed");
        }
        finally
        {
            ForgetFrame();
        }
    }

    // The lights of the scene the output shows, against camera, the directional ones first; a scene without them is lit
    // by none. Gives how many there are.
    private int CollectLights(Camera camera, out int directional)
    {
        directional = 0;
        sunlightAirs.Clear();
        if (Scene is not { } scene || !scene.Satellites.TryGet<LightManager>(out var lightManager))
        {
            return 0;
        }

        var count = Append(lightManager.DirectionalLights, camera, 0);
        directional = count;
        FilterSunlight(scene, camera, lightManager.DirectionalLights, directional);
        count = Append(lightManager.PointLights, camera, count);
        return Append(lightManager.SpotLights, camera, count);
    }

    private int Append(IReadOnlyList<Light> lights, Camera camera, int count)
    {
        for (int i = 0; i < lights.Count && count < MaxLights; i++)
        {
            var light = lights[i];
            if (Lights(light))
            {
                frameLights[count++] = light.ToClusterLight(camera);
            }
        }

        return count;
    }

    private static bool Lights(Light light) => light.IsEnabled && light.Owner is { Visible: true };

    // The first count of the frame's lights - the directional ones, in the order Append took them - as the world's filters
    // say they reach the scene, and the air they go through; a filter that fails is said in the log.
    private void FilterSunlight(Scene scene, Camera camera, IReadOnlyList<Light> lights, int count)
    {
        foreach (var filter in EntityWorld.GetServices<ISunlightFilter>())
        {
            try
            {
                filter.CollectAirs(GraphicsDevice, scene, camera, sunlightAirs);
                var index = 0;
                for (int i = 0; i < lights.Count && index < count; i++)
                {
                    if (Lights(lights[i]))
                    {
                        Filter(filter, scene, camera, lights[i], ref frameLights[index++]);
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "{Filter} failed to say how the sunlight reaches the scene",
                    filter.GetType().Name);
            }
        }
    }

    private static void Filter(ISunlightFilter filter, Scene scene, Camera camera, Light light, ref ClusterLight lit)
    {
        var color = lit.ColorCosOuter;
        var sunlight = filter.Reaching(scene, camera, light,
            new Sunlight(light.Direction, new Vector3F(color.X, color.Y, color.Z)));
        var direction = Vector3F.Normalize(Vector3F.TransformNormal(sunlight.Direction, camera.ViewMatrix));
        lit.ColorCosOuter = new Vector4F(sunlight.Color, color.W);
        lit.DirectionCosInner = new Vector4F(direction, lit.DirectionCosInner.W);
    }

    private void SetFrameParameters(Camera camera, Viewport viewport, int frame, int directional, int count, ulong lights)
    {
        var near = Math.Max(camera.ZNear, 1e-3f);
        var far = Math.Max(Math.Min(camera.ZFar, ClusterFar), near * 2);
        var projection = camera.ProjectionMatrix;

        effect.Lights.SetValue(lights);
        effect.ClusterCounts.SetValue(clusterCounts[frame].GetDeviceAddress());
        effect.ClusterLights.SetValue(clusterLists[frame].GetDeviceAddress());
        effect.LightCount.SetValue((uint)count);
        effect.DirectionalCount.SetValue((uint)directional);
        effect.ClusterDepth.SetValue(new Vector4F(near, far, ClusterSlices / MathF.Log(far / near), MathF.Log(near)));
        effect.InverseScale.SetValue(new Vector2F(1f / projection.M11, 1f / projection.M22));
        effect.ClusterW.SetValue(new Vector2F(projection.M34, projection.M44));
        effect.ViewportRect.SetValue(new Vector4F(viewport.X, viewport.Y, viewport.Width, viewport.Height));
        effect.Ambient.SetValue(Ambient);
        effect.SunlightAirs.SetValue(sunlightAirs.Count > 0
            ? GraphicsDevice.UploadFrameData<SunlightAir>(CollectionsMarshal.AsSpan(sunlightAirs))
            : 0);
        effect.SunlightAirCount.SetValue((uint)sunlightAirs.Count);
        // Anisotropic, so a surface seen at a slant keeps its detail sharp along it without shimmering across it.
        effect.SampleType.SetResource(SamplerStates.AnisotropicRepeat);
        effect.ClampedSampleType.SetResource(SamplerStates.AnisotropicClampToEdge);
    }

    // The environment PBR surfaces are lit by: the skybox's map at its strength, or a white cube in the ambient light's
    // color.
    private void SetEnvironment(Camera camera)
    {
        effect.EnvironmentIntensity.SetValue(background.Skybox != null ? new Vector3F(background.SkyboxStrength) : Ambient);
        effect.SkyFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix) * background.SkyFromWorld);
        effect.EnvironmentIrradiance.SetResource(background.EnvironmentIrradiance);
        effect.EnvironmentReflection.SetResource(background.EnvironmentReflection);
        effect.EnvironmentSampler.SetResource(SamplerStates.LinearClampToEdge);
        SetCaptures(camera);
    }

    /// <summary>The very first of the frame: its <see cref="SceneBackgroundProcessor"/> calls it before the skybox. A high
    /// dynamic range target is opened here, so the skybox, the tools under the scene and the scene go into it alike and
    /// through one tone curve, which the scene's draw closes it with. False for a scene not drawn this frame - one
    /// switched off is not prepared anew.</summary>
    internal bool BeginFrame()
    {
        if (!IsEnabled || !prepared || Window?.Camera == null)
        {
            return false;
        }

        if (highDynamicRange)
        {
            EnterSceneLight();
        }

        return true;
    }

    /// <summary>The camera the scene was drawn with this frame, for its <see cref="FrameOverlayProcessor"/>; null for a
    /// scene not drawn this frame.</summary>
    internal Camera FrameCamera => IsEnabled && prepared ? ActiveCamera : null;

    // Leaves the output's frame for the scene's light, cleared to nothing: its alpha is how much the scene covers, which
    // the tone curve lays it over the output's frame by.
    private void EnterSceneLight()
    {
        EnsureSceneLight(GraphicsDevice.CurrentRenderTarget, GraphicsDevice.MSAALevel);
        sceneLightTarget[0] = sceneLight;
        ResolveSceneDepthFromSceneLight();
        LeaveFrameFor(sceneLightTarget);
        sceneLightEntered = true;
    }

    // Brings the scene's light onto the output's frame through the tone curve, with its glow; nothing while it is not
    // entered.
    private void LeaveSceneLight()
    {
        if (!sceneLightEntered)
        {
            return;
        }

        sceneLightEntered = false;
        GraphicsDevice.SuspendRendering();
        try
        {
            FinishSceneLight();
        }
        finally
        {
            ReturnToFrame();
        }

        ToneMapSceneLight();
    }

    // The scene's light, drawn, readied to be read, and its brightest light spread into the glow by its share.
    private void FinishSceneLight()
    {
        var device = GraphicsDevice;
        device.TransitionToShaderRead(sceneLight);
        if (!ReferenceEquals(sceneLight.ResolveTexture, sceneLight))
        {
            // The tone curve reads each sample of it; the glow, the resolved copy.
            device.InsertImageMemoryBarrier(device.CurrentCommandBuffer, sceneLight, AccessFlagBits2.ColorAttachmentWriteBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit);
        }

        var copies = sceneLight.GlowCopies;
        glowShare = glow > 0 && copies.Count > 0 ? Math.Clamp(glow, 0f, 1f) : 0f;
        if (glowShare > 0)
        {
            DrawGlow(copies);
        }
    }

    // The light copied smaller and smaller, then each copy blurred and added to the one twice its size.
    private void DrawGlow(IReadOnlyList<IRenderTarget> copies)
    {
        toneMapEffect.EdgeSampler.SetResource(SamplerStates.LinearClampToEdge);
        ITexture source = sceneLight.ResolveTexture;
        foreach (var copy in copies)
        {
            DrawGlowStep(toneMapEffect.ToneMapGlowDownPass, source, copy, ColorBlendEquations.Opaque, adding: false);
            source = copy;
        }

        for (var i = copies.Count - 2; i >= 0; i--)
        {
            DrawGlowStep(toneMapEffect.ToneMapGlowUpPass, copies[i + 1], copies[i], ColorBlendEquations.Sum, adding: true);
        }
    }

    // One step of the glow: the source read into the copy, which it replaces or is added to.
    private void DrawGlowStep(IEffectPass pass, ITexture source, IRenderTarget copy, ColorBlendEquationEXT blend,
        bool adding)
    {
        toneMapEffect.GlowSource.SetValue(GraphicsDevice.MainDevice.DescriptorManager.TextureIndex(source));
        toneMapEffect.GlowStep.SetValue(new Vector4F(1f / copy.Width, 1f / copy.Height, 1f / source.Width,
            1f / source.Height));
        DrawInto(copy, pass, blend, adding);
    }

    // The scene's light laid over the output's frame through the tone curve, exposure stops brighter, with its glow:
    // where it covers nothing, what is behind shows.
    private void ToneMapSceneLight()
    {
        var descriptors = GraphicsDevice.MainDevice.DescriptorManager;
        var copies = sceneLight.GlowCopies;
        toneMapEffect.EdgeSampler.SetResource(SamplerStates.LinearClampToEdge);
        // Without a glow, the light itself stands in for it, its share none.
        toneMapEffect.Glow.SetValue(descriptors.TextureIndex(glowShare > 0 ? copies[0].ResolveTexture
            : sceneLight.ResolveTexture));
        toneMapEffect.ToneMapping.SetValue(new Vector4F(MathF.Pow(2f, exposure), glowShare, Math.Max(1, copies.Count), 0f));
        toneMapEffect.FrameStep.SetValue(new Vector2F(1f / sceneLight.Width, 1f / sceneLight.Height));
        if (!ReferenceEquals(sceneLight.ResolveTexture, sceneLight))
        {
            toneMapEffect.SceneSamples.SetResource(sceneLight);
            toneMapEffect.SceneLightSamples.SetValue((uint)sceneLight.MSAALevel);
            DrawOverTarget(toneMapEffect.ToneMapFrameSamplesPass, ColorBlendEquations.Premultiplied);
        }
        else
        {
            toneMapEffect.SceneLight.SetValue(descriptors.TextureIndex(sceneLight.ResolveTexture));
            DrawOverTarget(toneMapEffect.ToneMapFramePass, ColorBlendEquations.Premultiplied);
        }
    }

    // The scene's light the size and samples of the output's frame: made anew when that changes, the old one let go once
    // the frames in flight are done with it.
    private void EnsureSceneLight(IRenderTarget output, MSAALevel samples)
    {
        if (sceneLight is { IsDisposed: false } && sceneLight.Width == output.Width
            && sceneLight.Height == output.Height && sceneLight.MSAALevel == samples)
        {
            return;
        }

        ReleaseSceneLight();
        sceneLight = HdrRenderTarget.New(GraphicsDevice, output.Width, output.Height, samples, "Scene light");
    }

    // By the device that made it, which may no longer be the processor's.
    private void ReleaseSceneLight()
    {
        if (sceneLight is { IsDisposed: false })
        {
            sceneLight.GraphicsDevice.AddToDeferDisposeQueue(sceneLight);
        }

        sceneLight = null;
    }

    private void OnDraw(Entity entity)
    {
        try
        {
            DrawTree(entity);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Draw failed for entity {Entity}", entity.Name);
        }
        finally
        {
            walk.Clear();
        }
    }

    private void DrawTree(Entity root)
    {
        walk.Push(new WalkStep(root, null, false));
        while (walk.Count > 0)
        {
            var step = walk.Pop();
            var entity = step.Entity;
            var display = step.Display;
            if (FollowsEditorDisplay && !capturing
                && entity.GetComponent<EditorDisplay>() is { IsEnabled: true, Display: not EntityDisplay.Inherited } own)
            {
                display = own;
            }

            // Carried down the walk: an entity selected, or one it stands under.
            var underSelected = ShowsSelectedColliders && !capturing && (step.UnderSelected || entity.IsSelected);
            if (!DrawEntity(entity, display, underSelected))
            {
                continue;
            }

            foreach (var child in entity.Dependencies.AsSpan())
            {
                if (child != null) walk.Push(new WalkStep(child, display, underSelected));
            }
        }
    }

    // An entity still to draw, with the display it is drawn by and whether it is selected or stands under what is.
    private readonly record struct WalkStep(Entity Entity, EditorDisplay Display, bool UnderSelected);

    private bool DrawEntity(Entity entity, EditorDisplay display, bool underSelected)
    {
        if (!entity.Visible)
        {
            return false;
        }

        if (underSelected && entity.GetComponent<EnvironmentCapture>() is { } capture)
        {
            captureFrames.Add(capture);
        }

        // Colliders are for the physics only: a mesh without one is still drawn, culled by its box in the scene's index.
        var collider = entity.GetComponent<Collider>();
        var meshData = entity.GetComponent<MeshData>();
        var shown = display?.Display ?? EntityDisplay.AsView;
        var drawsMesh = meshData is { Mesh: not null, IsEnabled: true, IsDrawn: true } && shown != EntityDisplay.Collider;
        if (collider == null && !drawsMesh)
        {
            return true;
        }

        var inView = InView(entity, collider);
        if (collider != null && inView && !capturing && collider.ContainsDataFor(ActiveCamera)
            && (collider.DisplayCollider || ShowColliders || shown == EntityDisplay.Collider
                || underSelected && collider.IsEnabled))
        {
            colliders.Add((entity, collider));
        }

        if (!drawsMesh)
        {
            return true;
        }

        var triangles = TriangleCount(meshData);
        trianglesInScene += triangles;
        if (!inView)
        {
            return true;
        }

        var material = entity.GetComponent<Material>();
        if (capturing)
        {
            if (!IsMaskedOut(material) && material?.AlphaMode != AlphaMode.Blend)
            {
                Enqueue(entity, meshData, material, WorldInCapture(entity));
            }

            return true;
        }

        var transformation = entity.Transform.GetMetadata(ActiveCamera);
        if (!transformation.Enabled)
        {
            return true;
        }

        var (shaded, wired) = Drawn(Display, shown);
        shaded &= !IsMaskedOut(material);
        if (!shaded && !wired)
        {
            return true;
        }

        // A blended surface's wire is drawn after it, not faded with it.
        var blended = shaded && material?.AlphaMode == AlphaMode.Blend;
        trianglesCounted += triangles;
        if (shaded)
        {
            Enqueue(entity, meshData, material, transformation.WorldMatrixF);
        }

        if (wired)
        {
            var world = transformation.WorldMatrixF;
            var (first, count) = meshData.RenderMode == MeshRenderMode.Skinned
                ? PaletteOf(entity.GetComponent<Skin>(), world)
                : default;
            (blended ? wiresOverBlended : wires).Add(new MeshWire(meshData, world, shaded, first, count));
        }

        return true;
    }

    // Where the entity stands against the capture's camera: the way from it taken in double, as for a window's camera,
    // from the world matrix the window's camera worked out this frame when it has one.
    private Matrix4x4F WorldInCapture(Entity entity)
    {
        var world = entity.Transform.GetWorldMatrix(Window.Camera);
        world.TranslationVector -= cameraPosition.ToVector();
        return world.As<float>();
    }

    private bool InView(Entity entity, Collider collider)
    {
        var frustum = ActiveCamera.Frustum;
        if (frustum == default)
        {
            return true;
        }

        if (sceneIndex != null && sceneIndex.TryGetBox(entity, out var box))
        {
            // A capture takes nothing wholly farther off than its range.
            if (capturing)
            {
                var near = box.Minimum - cameraPosition.ToVector();
                var far = box.Maximum - cameraPosition.ToVector();
                if (Vector3<double>.Max(Vector3<double>.Max(near, -far), Vector3<double>.Zero).Length() > ActiveCamera.ZFar)
                {
                    return false;
                }
            }

            return ActiveCamera.Sees(box, cameraPosition);
        }

        // A mesh the index leaves out - one on the view's own camera - has no place for this view; with no index, every
        // mesh is.
        if (collider == null)
        {
            return sceneIndex == null;
        }

        return !collider.ContainsDataFor(ActiveCamera) || entity.ContainsComponent<Skin>()
               || collider.IsInsideCameraFrustum(ActiveCamera) != ContainmentType.Disjoint;
    }

    // A masked color without a texture is the same alpha all over: below the cutoff, none of it is drawn.
    private static bool IsMaskedOut(Material material)
    {
        return material is { IsMasked: true } && LiveTexture(material.Texture) == null
               && material.DiffuseColor.W < material.AlphaCutoff;
    }

    private static long TriangleCount(MeshData meshData)
    {
        var mesh = meshData.Mesh;
        long corners = mesh.HasIndices ? mesh.Indices.Length : mesh.Points?.Length ?? 0;
        return (meshData.TopologyOverride ?? mesh.MeshTopology) switch
        {
            PrimitiveTopology.TriangleList => corners / 3,
            PrimitiveTopology.TriangleStrip or PrimitiveTopology.TriangleFan => Math.Max(corners - 2, 0),
            _ => 0
        };
    }

    // A skinned mesh bends with its joints first, so its lines are drawn by the skinned pass, one copy with its palette.
    private void DrawWire(in MeshWire wire, ulong paletteAddress)
    {
        var meshData = wire.Data;
        var overShaded = wire.OverShaded;
        var skinned = meshData.RenderMode == MeshRenderMode.Skinned;
        if (skinned)
        {
            basicEffect.ViewProjection.SetValue(ActiveCamera.ViewProjectionMatrix);
            basicEffect.View.SetValue(ActiveCamera.ViewMatrix);
            basicEffect.Joints.SetValue(paletteAddress + wire.PaletteFirst * (ulong)Unsafe.SizeOf<Matrix4x4F>());
            basicEffect.JointCount.SetValue(wire.PaletteCount);
            GizmoInstance[] copy =
                [new GizmoInstance(wire.World, new Vector4F(GraphicsDevice.CurrentRenderTarget.ToTargetColorSpace(WireColor), 1f))];
            basicEffect.Instances.SetValue(GraphicsDevice.UploadFrameData<GizmoInstance>(copy));
            basicEffect.BasicSkinnedFlatInstancedPass.Apply();
        }
        else
        {
            basicEffect.Wvp.SetValue(wire.World * ActiveCamera.ViewProjectionMatrix);
            basicEffect.MeshColor.SetValue(GraphicsDevice.CurrentRenderTarget.ToTargetColorSpace(WireColor));
            basicEffect.BasicColoredPass.Apply();
        }

        if (overShaded)
        {
            // Toward the eye: the depth is reversed, so nearer is greater.
            GraphicsDevice.DepthBiasEnabled = true;
            GraphicsDevice.DepthBiasConstantFactor = 1;
            GraphicsDevice.DepthBiasSlopeFactor = 1;
        }

        try
        {
            var state = new RenderState(true, CullModeFlagBits.None, meshData.DepthTestEnabled,
                !overShaded && meshData.DepthWriteEnabled, meshData.TopologyOverride);
            var vertexType = skinned ? meshData.ResolveVertexType() : typeof(MeshVertex);
            geometryCache.GetOrCreate(meshData.Mesh, vertexType).Draw(GraphicsDevice, state);
        }
        finally
        {
            GraphicsDevice.DepthBiasEnabled = false;
            GraphicsDevice.DepthBiasConstantFactor = 0;
            GraphicsDevice.DepthBiasSlopeFactor = 0;
        }
    }

    private void Enqueue(Entity entity, MeshData meshData, Material material, in Matrix4x4F world)
    {
        var texture = LiveTexture(material?.Texture);
        var skinned = meshData.RenderMode == MeshRenderMode.Skinned;
        var textured = texture != null;
        var alphaMode = material?.AlphaMode ?? AlphaMode.Opaque;
        var albedo = AlbedoOf(material, alphaMode);
        var alphaCutoff = alphaMode == AlphaMode.Mask ? material.AlphaCutoff : 0f;
        // A see-through surface goes into the weighted layers, in any order, tested against the depth but not writing
        // it.
        var seeThrough = alphaMode == AlphaMode.Blend;
        var physical = material?.Lighting == LightingModel.PBR;
        var pass = physical
            ? PBRPassOf(skinned, masked: alphaMode == AlphaMode.Mask, seeThrough)
            : PassOf(skinned, textured, masked: alphaMode == AlphaMode.Mask, seeThrough);
        var geometry = geometryCache.GetOrCreate(meshData.Mesh, meshData.ResolveVertexType());
        var (first, count) = skinned ? PaletteOf(entity.GetComponent<Skin>(), world) : default;
        var textureIndex = IndexOf(texture);
        var emissive = IndexOf(LiveTexture(material?.EmissiveTexture));
        var maps = physical
            ? new MaterialMapIndices(IndexOf(LiveTexture(material.MetallicRoughnessTexture)),
                IndexOf(LiveTexture(material.NormalTexture)), IndexOf(LiveTexture(material.OcclusionTexture)), emissive)
            : MaterialMapIndices.None with { Emissive = emissive };
        var surface = material == null
            ? default
            : new Vector4F(material.MetallicFactor, material.RoughnessFactor, material.NormalScale, material.OcclusionStrength);
        var emission = material == null
            ? default
            : material.Emission with { W = physical && material.IsNormalMapInObjectSpace ? 1 : 0 };
        var morph = meshData.Morphs
            ? new Vector4F(meshData.MorphStart, meshData.MorphEnd, meshData.CoarserEdges | meshData.FinerEdges << 4, 0)
            : default;
        // A ground colored pixel by pixel lays its layers by its own shares, not a map's.
        var coloring = physical && maps.Normal != MeshInstance.NoMap ? ColoringOf(material.GroundColoring) : MeshInstance.NoMap;
        var groundCenter = coloring != MeshInstance.NoMap && material.GroundCenter is { } center
            ? new Vector4F(center.As<float>(), 1)
            : default;
        var groundDetailPlace = coloring != MeshInstance.NoMap ? GroundDetailPlaceOf(entity, material) : default;
        var layers = physical ? material.Layers : null;
        var weights = layers != null ? IndexOf(LiveTexture(material.LayerWeights)) : MeshInstance.NoMap;
        var laid = layers != null && (weights != MeshInstance.NoMap || coloring != MeshInstance.NoMap);
        var layerTiles = laid ? TilesOf(layers) : MeshInstance.NoLayerTiles;
        // From the mesh's place in its parent, in double: a piece far out has its tiles run on from its neighbour's.
        var layerOrigin = laid ? LayerOrigin.Of(entity.Transform.Position.ToVector(), layers.TileSize) : default;
        var instance = new MeshInstance(world, albedo, first, count, textureIndex, alphaCutoff, emission, surface, maps,
            morph, layerTiles, layerOrigin, layers?.TileSize ?? 0, weights, material?.TextureEdge == TextureEdge.Clamp,
            coloring, groundCenter, groundDetailPlace);

        var key = new MeshDrawKey(geometry, pass, MeshRenderExtensions.CullModeOf(material, world), meshData.DepthTestEnabled,
            !seeThrough && meshData.DepthWriteEnabled, meshData.IsWireFrame, meshData.TopologyOverride);
        if (!groups.TryGetValue(key, out var group))
        {
            group = spareGroups.Count > 0 ? spareGroups.Pop() : new MeshDrawGroup();
            group.Key = key;
            groups.Add(key, group);
            var kind = seeThrough ? weightedGroups : groupsDrawn;
            group.Met = kind.Count;
            kind.Add(group);
        }

        group.Instances.Add(instance);
        // The world is the eye's own: its translation is how far the copy's origin is.
        group.NearestSquared = Math.Min(group.NearestSquared,
            world.M41 * world.M41 + world.M42 * world.M42 + world.M43 * world.M43);
    }

    private uint IndexOf(Texture texture) =>
        texture == null ? MeshInstance.NoMap : GraphicsDevice.MainDevice.DescriptorManager.TextureIndex(texture);

    private static Texture LiveTexture(Texture texture) => texture is { IsDisposed: false } ? texture : null;

    // A set's tiles by index, none past its last - or for one let go of.
    private Vector4<uint> TilesOf(SurfaceLayers layers)
    {
        var tiles = layers.Tiles;
        uint TileAt(int at) => at < tiles.Count ? IndexOf(LiveTexture(tiles[at])) : MeshInstance.NoMap;
        return new Vector4<uint>(TileAt(0), TileAt(1), TileAt(2), TileAt(3));
    }

    // A ground's coloring by its place in the frame's colorings, added the first time a copy reads it; none for none.
    private uint ColoringOf(GroundColoring coloring)
    {
        if (coloring == null)
            return MeshInstance.NoMap;
        if (frameColorings.TryGetValue(coloring, out var known))
            return known;

        var index = (uint)colorings.Count;
        colorings.Add(new GroundColoringData(coloring));
        frameColorings.Add(coloring, index);
        return index;
    }

    // Where a ground's mesh origin falls in the span its finer relief repeats over: from its ball's centre, or from its
    // parent's origin when it is flat; none without finer relief.
    private static Vector4F GroundDetailPlaceOf(Entity entity, Material material)
    {
        var wavelength = material.GroundColoring.DetailWavelength;
        if (!(wavelength > 0) || material.GroundColoring.DetailOctaves <= 0)
            return default;

        var origin = material.GroundCenter is { } center ? -center : entity.Transform.Position.ToVector();
        return PlaceInSpan(origin, wavelength * GroundDetailCells);
    }

    // Where a point falls in a span that repeats along each axis, from 0 to the span - worked out in double, so the
    // float the shaders take is as fine far away as near; w: the span.
    private static Vector4F PlaceInSpan(Vector3<double> at, float span)
    {
        double InSpan(double along) => along - Math.Floor(along / span) * span;
        return new Vector4F((float)InSpan(at.X), (float)InSpan(at.Y), (float)InSpan(at.Z), span);
    }

    // A PBR pass reads a texture when it has one, so one pass serves a surface with or without.
    private IEffectPass PBRPassOf(bool skinned, bool masked, bool seeThrough)
    {
        if (seeThrough)
            return skinned ? effect.PBRSkinnedWeightedPass : effect.PBRWeightedPass;
        if (masked)
            return skinned ? effect.PBRSkinnedMaskedPass : effect.PBRMaskedPass;
        return skinned ? effect.PBRSkinnedOpaquePass : effect.PBROpaquePass;
    }

    // Only a textured surface's alpha changes across it, so only a textured pass is masked: a discard costs the early
    // depth test.
    private IEffectPass PassOf(bool skinned, bool textured, bool masked, bool seeThrough)
    {
        if (seeThrough)
        {
            if (skinned)
                return textured ? effect.ForwardPlusSkinnedWeightedTexturedPass : effect.ForwardPlusSkinnedWeightedColoredPass;
            return textured ? effect.ForwardPlusWeightedTexturedPass : effect.ForwardPlusWeightedColoredPass;
        }

        if (!textured)
            return skinned ? effect.ForwardPlusSkinnedColoredPass : effect.ForwardPlusColoredPass;
        if (masked)
            return skinned ? effect.ForwardPlusSkinnedMaskedTexturedPass : effect.ForwardPlusMaskedTexturedPass;
        return skinned ? effect.ForwardPlusSkinnedTexturedPass : effect.ForwardPlusTexturedPass;
    }

    private (uint First, uint Count) PaletteOf(Skin skin, in Matrix4x4F mesh)
    {
        if (skin == null)
        {
            return default;
        }

        if (framePalettes.TryGetValue((skin.Skeleton, mesh), out var known))
        {
            return known;
        }

        var joints = skin.Joints.Count;
        if (palettes.Length < paletteMatrices + joints)
        {
            Array.Resize(ref palettes, Math.Max(palettes.Length * 2, paletteMatrices + joints));
        }

        var filled = skin.FillPalette(palettes.AsSpan(paletteMatrices, joints), ActiveCamera);
        var palette = ((uint)paletteMatrices, (uint)filled);
        paletteMatrices += filled;
        framePalettes.Add((skin.Skeleton, mesh), palette);
        return palette;
    }

    // The opaque groups' copies, then the see-through ones.
    private void UploadInstances(ulong paletteAddress)
    {
        var count = PlaceGroups(groupsDrawn, 0);
        count = PlaceGroups(weightedGroups, count);
        if (count == 0)
        {
            return;
        }

        if (instances.Length < count)
        {
            Array.Resize(ref instances, Math.Max(instances.Length * 2, count));
        }

        CopyInstances(groupsDrawn);
        CopyInstances(weightedGroups);
        var instanceAddress = GraphicsDevice.UploadFrameData<MeshInstance>(instances.AsSpan(0, count));
        effect.Instances.SetValue(instanceAddress);
        effect.Palettes.SetValue(paletteAddress);
        effect.GroundColorings.SetValue(GraphicsDevice.UploadFrameData<GroundColoringData>(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(colorings)));
    }

    // Where each group's copies start in the frame's instances, from first on; gives where the next group starts.
    private static int PlaceGroups(List<MeshDrawGroup> placed, int first)
    {
        foreach (var group in placed)
        {
            group.First = (uint)first;
            first += group.Instances.Count;
        }

        return first;
    }

    private void CopyInstances(List<MeshDrawGroup> copied)
    {
        foreach (var group in copied)
        {
            CollectionsMarshal.AsSpan(group.Instances).CopyTo(instances.AsSpan((int)group.First));
        }
    }

    /// <summary>The <paramref name="opaque"/> groups nearest first; as near, in the order they were met.</summary>
    internal static void SortNearestFirst(List<MeshDrawGroup> opaque) => opaque.Sort(NearerFirst);

    private void DrawGroups(List<MeshDrawGroup> drawn)
    {
        foreach (var group in drawn)
        {
            var key = group.Key;
            effect.InstanceBase.SetValue(group.First);
            key.Pass.Apply();
            key.Geometry.Draw(GraphicsDevice, key.State, (uint)group.Instances.Count);
        }
    }

    // The scene's depth readied, before the frame's rendering begins, to be copied for the world's scene-light drawings;
    // nothing when there are none. A failure is said in the log, and they draw without it.
    private void ReadySceneDepthForDrawings()
    {
        if (EntityWorld.GetServices<ISceneLightDrawing>().Length == 0)
        {
            ReleaseSceneDepth();
            return;
        }

        try
        {
            ReadySceneDepth();
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Readying the scene's depth for what is drawn into its light failed");
        }
    }

    // The scene's depth resolved from the scene's light, which the scene's surfaces are drawn in: not from the frame's
    // own rendering, which it is entered from with nothing drawn. A failure is said in the log, and the drawings draw
    // without it.
    private void ResolveSceneDepthFromSceneLight()
    {
        if (!sceneDepthReady || sceneDepthResolving)
        {
            return;
        }

        try
        {
            ResolveSceneDepth();
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Readying the scene's depth for what is drawn into its light failed");
        }
    }

    // The depth drawn so far, copied for the world's scene-light drawings to read; null when there are none, or when the
    // copy fails - said in the log, and they draw without it.
    private ITexture CopySceneDepthForDrawings()
    {
        try
        {
            return CopySceneDepth();
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "Copying the scene's depth for what is drawn into its light failed");
            return null;
        }
    }

    // What the world's services draw into the scene's light their own way, in the services' order, reading depth - the
    // scene's opaque surfaces' - when there is one; one that fails is said in the log and the rest still draw. Gives the
    // calls made.
    private int DrawSceneLightDrawings(ITexture depth)
    {
        var calls = 0;
        foreach (var drawing in EntityWorld.GetServices<ISceneLightDrawing>())
        {
            try
            {
                calls += drawing.DrawInSceneLight(GraphicsDevice, ActiveCamera, Scene, depth);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "Drawing {Drawing} into the scene's light failed", drawing.GetType().Name);
            }
        }

        return calls;
    }

    // The see-through surfaces, in any order, into the weighted layers - beside the frame, tested against its depth -
    // then their average laid over the frame as much as they cover it. Gives the calls made.
    private int DrawSeeThrough()
    {
        if (weightedGroups.Count == 0)
        {
            return 0;
        }

        var device = GraphicsDevice;
        EnsureWeightedLayers(device.CurrentRenderTarget, device.MSAALevel);
        weightedTargets[0] = weightedSums;
        weightedTargets[1] = weightedCoverage;
        // Every channel: the sums' alpha is the sum of the weights the color is divided by, whatever the frame's mask.
        LeaveFrameFor(weightedTargets);
        try
        {
            device.TargetBlendEquations = WeightedBlends;
            DrawGroups(weightedGroups);
        }
        finally
        {
            // Closed before the frame opens again, even when a draw threw.
            device.TargetBlendEquations = null;
            device.SuspendRendering();
            device.TransitionToShaderRead(weightedSums);
            device.TransitionToShaderRead(weightedCoverage);
            ReturnToFrame();
        }

        Composite();
        return weightedGroups.Count;
    }

    private void Composite()
    {
        var descriptors = GraphicsDevice.MainDevice.DescriptorManager;
        effect.AccumulatedTexture.SetValue(descriptors.TextureIndex(weightedSums.ResolveTexture));
        effect.CoverageTexture.SetValue(descriptors.TextureIndex(weightedCoverage.ResolveTexture));
        DrawOverTarget(effect.ForwardPlusWeightedCompositePass, ColorBlendEquations.AlphaBlend);
    }

    // The layers the size and samples of the frame they go over: made anew when it changes, the old ones let go once the
    // frames in flight are done with them.
    private void EnsureWeightedLayers(IRenderTarget frame, MSAALevel samples)
    {
        if (weightedSums is { IsDisposed: false } && weightedSums.Width == frame.Width
            && weightedSums.Height == frame.Height && weightedSums.MSAALevel == samples)
        {
            return;
        }

        ReleaseWeightedLayers();
        weightedSums = GraphicsDevice.CreateRenderTarget(frame.Width, frame.Height, samples,
            Format.R16G16B16A16_SFLOAT, ImageUsageFlagBits.SampledBit, ImageLayout.ColorAttachmentOptimal, "See-through sums");
        weightedCoverage = GraphicsDevice.CreateRenderTarget(frame.Width, frame.Height, samples,
            Format.R16_SFLOAT, ImageUsageFlagBits.SampledBit, ImageLayout.ColorAttachmentOptimal, "See-through coverage");
    }

    // Each by the device that made it, which may no longer be the processor's.
    private void ReleaseWeightedLayers()
    {
        foreach (var layer in (ReadOnlySpan<IRenderTarget>)[weightedSums, weightedCoverage])
        {
            if (layer is IDisposable disposable && !layer.IsDisposed)
                layer.GraphicsDevice.AddToDeferDisposeQueue(disposable);
        }

        weightedSums = null;
        weightedCoverage = null;
    }

    private void DrawWires(List<MeshWire> drawn, ulong paletteAddress)
    {
        foreach (var wire in drawn)
        {
            DrawWire(wire, paletteAddress);
        }
    }

    private void DrawLines(ulong paletteAddress)
    {
        DrawWires(wires, paletteAddress);

        foreach (var (entity, collider) in colliders)
        {
            DrawCollider(entity, collider);
        }

        foreach (var capture in captureFrames)
        {
            DrawCaptureFrame(capture);
        }
    }

    private void ForgetFrame()
    {
        Recycle(groupsDrawn);
        Recycle(weightedGroups);
        groups.Clear();
        framePalettes.Clear();
        paletteMatrices = 0;
        frameColorings.Clear();
        colorings.Clear();
        wires.Clear();
        wiresOverBlended.Clear();
        colliders.Clear();
        captureFrames.Clear();
    }

    private void Recycle(List<MeshDrawGroup> recycled)
    {
        foreach (var group in recycled)
        {
            group.Instances.Clear();
            group.Key = default;
            group.NearestSquared = float.MaxValue;
            spareGroups.Push(group);
        }

        recycled.Clear();
    }

    // The whole outline first, dimmed, through whatever hides it - a ground's collider under the ground's coarser mesh -
    // then what is seen of it over that, in its own color.
    private void DrawCollider(Entity entity, Collider collider)
    {
        if (collider.GetVisualRepresentation() is not { } outline)
        {
            return;
        }

        var transform = entity.Transform.GetMetadata(ActiveCamera);
        var geometry = geometryCache.GetOrCreate(outline, typeof(MeshVertex));
        basicEffect.Wvp.SetValue(transform.WorldMatrixF * ActiveCamera.ViewProjectionMatrix);
        // In front of the surface it lies on - a ground's collider on the ground's mesh - not in and out of it.
        basicEffect.TowardEye.SetValue(ColliderTowardEye);
        try
        {
            basicEffect.MeshColor.SetValue(GraphicsDevice.CurrentRenderTarget.ToTargetColorSpace(ColliderColor * HiddenLineShare));
            basicEffect.BasicColoredPass.Apply();
            geometry.Draw(GraphicsDevice, HiddenLines);
            basicEffect.MeshColor.SetValue(GraphicsDevice.CurrentRenderTarget.ToTargetColorSpace(ColliderColor));
            basicEffect.BasicColoredPass.Apply();
            geometry.Draw(GraphicsDevice, RenderState.Default);
        }
        finally
        {
            basicEffect.TowardEye.SetValue(0f);
        }
    }

    // The diffuse color's alpha counts unless the material is opaque.
    private Vector4F AlbedoOf(Material material, AlphaMode alphaMode)
    {
        if (material == null)
        {
            return new Vector4F(UntexturedColor, 1f);
        }

        var diffuse = material.DiffuseColor;
        var alpha = alphaMode == AlphaMode.Opaque ? 1f : diffuse.W;
        var color = diffuse.X + diffuse.Y + diffuse.Z > 0 ? new Vector3F(diffuse.X, diffuse.Y, diffuse.Z) : UntexturedColor;
        return new Vector4F(color, alpha);
    }

    // The window closed: what the world's drawings hold on its device let go of, and the scene's depth with it.
    public override void UnloadContent()
    {
        ReleaseSceneLightDrawings();
        ReleaseSceneDepth();
        base.UnloadContent();
    }

    // The world's scene-light drawings told the device they were drawn on is done with; one that fails is said in the
    // log and the rest still let go.
    private void ReleaseSceneLightDrawings()
    {
        if (sceneLightDrawnOn is not { } device)
        {
            return;
        }

        sceneLightDrawnOn = null;
        if (EntityWorld == null)
        {
            return;
        }

        foreach (var drawing in EntityWorld.GetServices<ISceneLightDrawing>())
        {
            try
            {
                drawing.ReleaseDevice(device);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "{Drawing} failed to let go of a device", drawing.GetType().Name);
            }
        }
    }

    private void ReleaseDeviceResources()
    {
        // The device drawn on so far: the output may have moved to another, GraphicsDevice already the new one.
        ReleaseSceneLightDrawings();
        ReleaseWeightedLayers();
        ReleaseSceneDepth();
        ReleaseSceneLight();
        ReleaseCaptures();
        toneMapEffect?.Dispose();
        geometryCache?.Dispose();
        effect?.Dispose();
        basicEffect?.Dispose();
        foreach (var buffer in clusterCounts)
        {
            buffer.Dispose();
        }

        foreach (var buffer in clusterLists)
        {
            buffer.Dispose();
        }

        clusterCounts = [];
        clusterLists = [];
        geometryCache = null;
        effect = null;
        toneMapEffect = null;
        basicEffect = null;
    }
}
