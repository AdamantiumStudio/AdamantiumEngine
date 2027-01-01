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
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Serilog;
using Buffer = Adamantium.Graphics.Buffer;
using HdrRenderTarget = Adamantium.Graphics.HdrRenderTarget;

namespace Adamantium.Engine.EntityServices;

/// <summary>
/// Draws the scene lit by its lights, clustered: before the frame a compute pass lists the point and spot lights that
/// reach each cluster of the view, and a pixel is shaded with its own cluster's list only. Directional lights reach
/// every pixel. The lights are the universe's <see cref="LightManager"/>'s, which has to be among its satellites.
/// </summary>
public partial class ForwardPlusRenderingProcessor : RenderingProcessor
{
    // What reads a view's lights and environment: the lit passes - some light their vertices - and the pass that sends
    // rays ahead of them.
    private const PipelineStages LightReaders =
        PipelineStages.VertexShader | PipelineStages.FragmentShader | PipelineStages.ComputeShader;

    private const uint ClusterSlices = 24;
    private const uint ClusterCount = 16 * 9 * ClusterSlices;
    private const uint MaxLightsPerCluster = 128;
    // How much nearer a collider's lines are drawn, as a share of their distance: two centimeters at ten meters.
    private const float ColliderTowardEye = 0.002f;
    /// <summary>How much nearer lines are drawn than the surface they are the wireframe of, as a share of their distance.
    /// </summary>
    protected const float LinesTowardEye = 0.005f;
    // How bright a collider's hidden lines are drawn, as a share of its color.
    private const float HiddenLineShare = 0.4f;

    // A collider's lines drawn through whatever hides them, leaving the depth as it was.
    private static readonly RenderState HiddenLines = new(false, CullMode.None, false, false, null);

    // What covers a collider tested against the frame's depth, written nowhere: only to mark in the stencil where it is in
    // front.
    private static readonly RenderState CoveringMark = new(false, CullMode.None, true, false, null);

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
    private IBuffer[] clusterCounts = [];
    private IBuffer[] clusterLists = [];
    private ForwardPlusEffect effect;
    private ToneMapEffect toneMapEffect;
    private HdrRenderTarget sceneLight;
    private bool sceneLightEntered;
    private readonly Stack<WalkStep> walk = new();
    private BasicEffect basicEffect;
    private MeshGeometryCache geometryCache;
    private SceneParticles particles;
    private SceneVisualEffects visualEffects;
    // When the last frame was drawn: the particles and effects are stepped up to it before the next one.
    private TimeSpan drawnAt;
    private bool prepared;
    private readonly Dictionary<MeshDrawKey, MeshDrawGroup> groups = new();
    private readonly List<MeshDrawGroup> groupsDrawn = [];
    private readonly Stack<MeshDrawGroup> spareGroups = new();
    private readonly List<MeshDrawGroup> weightedGroups = [];
    // Whether a derived processor has taken the view's see-through layers to lay over it itself (TakeSeeThrough).
    private bool seeThroughTaken;
    private IRenderTarget weightedSums;
    private IRenderTarget weightedCoverage;
    private readonly IRenderTarget[] weightedTargets = new IRenderTarget[2];
    private readonly IRenderTarget[] sceneLightTarget = new IRenderTarget[1];
    private RenderingService attachedTo;
    private SceneBackgroundProcessor background;
    private bool highDynamicRange;
    private bool capturing;
    private float exposure;
    private float glow;
    private float glowShare;
    private Color backgroundColor;
    private Vector3F ambient;

    // The weighted sums add up; the coverage is laid over what the layers before covered.
    private static readonly BlendEquation[] WeightedBlends =
        [ColorBlendEquations.Sum, ColorBlendEquations.Premultiplied];

    private readonly Dictionary<(Skeleton Skeleton, Matrix4x4F Mesh), (uint First, uint Count)> framePalettes = new();
    private MeshInstance[] instances = new MeshInstance[256];
    private Matrix4x4F[] palettes = [];
    private int paletteMatrices;
    private readonly List<MeshWire> wires = [];
    private readonly List<MeshWire> wiresOverBlended = [];
    private readonly List<(Entity Entity, ColliderOutline Outline)> colliders = [];
    private long trianglesCounted;
    private long trianglesInScene;
    private MeshletCounter meshletCounter;
    // Whether the frame being drawn has its meshlets counted.
    private bool countsFrame;
    private SceneIndex sceneIndex;
    private WorldPosition cameraPosition;

    /// <summary>The most lights one frame takes, directional ones included; the rest are left out.</summary>
    public const int MaxLights = 1024;

    /// <summary>The color of a surface that has neither a texture nor a diffuse color.</summary>
    public Vector3F UntexturedColor { get; set; } = new(0.75f, 0.75f, 0.75f);

    /// <summary>How far from the camera the clusters are sliced; what lies beyond has the last slice's lights.
    /// </summary>
    public float ClusterFar { get; set; } = 500f;

    /// <summary>The lights of the last frame, directional ones included.</summary>
    public int LightCount { get; private set; }

    /// <summary>The triangles of the meshes the last frame drew, those outside the view left out, and those
    /// <see cref="DrawIntoScene"/> counted as drawn.</summary>
    public long TrianglesDrawn { get; private set; }

    /// <summary>The triangles of every mesh the last frame would draw were it all in view: what
    /// <see cref="TrianglesDrawn"/> is out of.</summary>
    public long TrianglesInScene { get; private set; }

    /// <summary>The draw calls the last frame made for the meshes, their wireframes and colliders: copies of a mesh that
    /// share its pass, texture and state go in one.</summary>
    public int DrawCalls { get; private set; }

    /// <summary>The meshlets of the last frame the graphics card is done with; none while they are not counted
    /// (<see cref="CountsMeshlets"/>) or mesh shaders not used. For any thread.</summary>
    public MeshletCounts MeshletCounts =>
        CountsMeshlets && UsesMeshShaders && meshletCounter is { } counter ? counter.Read() : default;

    /// <summary>How the whole view draws meshes: shaded, as wireframes, both, by the colors of their meshlets, or by
    /// rays.</summary>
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

    /// <summary>Whether meshes are drawn by mesh shaders where the device has them, only the parts of each that can be
    /// seen; off, or on a device without them, by their vertices. Skinned meshes and wireframes always are.</summary>
    public bool UsesMeshShaders { get; set; }

    /// <summary>Whether what mesh shaders draw is counted, for <see cref="MeshletCounts"/>: off at first, as a frame
    /// takes the graphics card a little longer with it.</summary>
    public bool CountsMeshlets { get; set; }

    /// <summary>Whether <see cref="UsesMeshShaders"/> has an effect on <paramref name="device"/>: it needs task shaders
    /// too, which leave out the parts that cannot be seen.</summary>
    public static bool CanUseMeshShaders(IMainGraphicsDevice device) =>
        device is { IsMeshShaderEnabled: true, IsTaskShaderEnabled: true };

    /// <summary>The color colliders are drawn in.</summary>
    public Vector3F ColliderColor { get; set; } = new(0.57f, 0.96f, 0.55f);

    /// <summary>The color wireframes are drawn in.</summary>
    public Vector3F WireColor { get; set; } = new(0.55f, 0.65f, 0.8f);

    /// <summary>How much nearer a mesh's wireframe is drawn over its own shading, as a share of its distance: a depth bias
    /// moves the edges of triangles, but not the lines drawn for them where the card draws no triangle as its edges.
    /// </summary>
    protected float WireTowardEye => GraphicsDevice.MainDevice.IsFillModeNonSolidEnabled ? 0f : LinesTowardEye;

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
            _ => (view != ViewDisplay.Wireframe, view is ViewDisplay.Wireframe or ViewDisplay.ShadedWireframe),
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
        particles = new SceneParticles(GraphicsDevice);
        visualEffects = new SceneVisualEffects(GraphicsDevice);

        var frames = (int)Math.Max(1u, GraphicsDevice.MaxFramesInFlight);
        clusterCounts = new IBuffer[frames];
        clusterLists = new IBuffer[frames];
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
    }

    protected override void OnDetached()
    {
        attachedTo?.DetachProcessor(background);
        background = null;
        attachedTo = null;
        ReleaseDeviceResources();
        base.OnDetached();
    }

    public override void PreRender()
    {
        prepared = false;
        countsFrame = false;
        // Held for the frame: whether it is drawn into a high dynamic range target is decided once, here.
        var environment = Scene?.Environment;
        backgroundColor = new Color(environment?.BackgroundColor ?? Vector3F.Zero);
        ambient = environment?.Ambient
                  ?? SceneEnvironment.DefaultAmbientColor * SceneEnvironment.DefaultAmbientIntensity;
        GraphicsDevice.ClearColor = backgroundColor;
        var camera = Window.Camera;
        if (camera == null || effect == null)
        {
            return;
        }

        highDynamicRange = environment?.HighDynamicRange == true;
        mirrorsByRays = ReflectionLevel != ReflectionLevel.Off && environment?.HasTracedReflections == true;
        exposure = highDynamicRange ? environment.Exposure + SkyExposure : 0;
        glow = environment?.Glow ?? 0;
        // A capture is lit with no shadows by maps: they stand round the frame's own eye.
        shadowAddress = 0;
        TakeEnvironmentCaptures();
        PrepareSunShadows(camera);
        LightCount = PrepareView(camera, SceneViewport);
        if (Scene is { } scene)
        {
            particles.Step(scene, drawnAt);
            visualEffects.Step(scene, drawnAt);
        }
        else
        {
            particles.LetGoOfAll();
            visualEffects.LetGoOfAll();
        }

        // Only now: the captures taken before the frame are not of it.
        if (CountsMeshlets && UsesMeshShaders && CanUseMeshShaders(GraphicsDevice.MainDevice))
        {
            meshletCounter ??= new MeshletCounter(GraphicsDevice);
            meshletCounter.StartFrame();
            countsFrame = true;
        }

        prepared = true;
    }

    public override void EndDraw()
    {
        if (countsFrame)
        {
            meshletCounter.EndFrame();
            countsFrame = false;
        }

        EndRays();
        base.EndDraw();
    }

    /// <summary>What a derived processor draws of the scene its own way, after the opaque meshes and before the
    /// see-through ones, in every drawing of the scene - the frame's and each environment capture's face - through
    /// <see cref="RenderingProcessor.ActiveCamera"/>. The device's state is its own to set; the scene's drawing sets what
    /// it needs again after. Gives the draw calls it made.</summary>
    protected virtual int DrawIntoScene() => 0;

    /// <summary>The view's see-through layers for <see cref="DrawIntoScene"/> to lay over the frame itself, by what
    /// lies between the eye and them, such as the water the eye is in; they are not laid again after it. False with
    /// none, or taken already.</summary>
    /// <param name="sums">The layers' colors, each by its weight, in rgb, and their weights in alpha.</param>
    /// <param name="coverage">How much they cover in x, and that times how deep in the view they lie, in meters, in y.
    /// </param>
    protected bool TakeSeeThrough(out ITexture sums, out ITexture coverage)
    {
        sums = null;
        coverage = null;
        if (weightedGroups.Count == 0 || seeThroughTaken)
        {
            return false;
        }

        DrawSeeThroughLayers();
        seeThroughTaken = true;
        sums = weightedSums.ResolveTexture;
        coverage = weightedCoverage.ResolveTexture;
        return true;
    }

    /// <summary>The shape the physics takes <paramref name="entity"/> for with no <see cref="Collider"/> on it to tell -
    /// a derived processor's to give -, drawn as a collider is and when one would be; null for none.</summary>
    protected virtual ColliderOutline? OutlineWithoutCollider(Entity entity) => null;

    /// <summary>Adds what <see cref="DrawIntoScene"/> draws its own way to the counts: the triangles it holds,
    /// <paramref name="inScene"/>, and those of them it drew, <paramref name="drawn"/>.</summary>
    protected void CountTriangles(long inScene, long drawn)
    {
        trianglesInScene += inScene;
        trianglesCounted += drawn;
    }

    /// <summary>The sky a derived processor draws its own way, for the scene's PBR surfaces to take light from; null
    /// for none. A skybox shown lights them instead. Asked for before <see cref="PreRender"/>.</summary>
    protected internal virtual SkyLight SkyLight => null;

    /// <summary>How many stops brighter a high dynamic range frame takes its light under the sky a derived processor
    /// draws, over the scene's own <see cref="SceneEnvironment.Exposure"/>: as an eye gets used to a dusk.</summary>
    protected virtual float SkyExposure => 0;

    /// <summary>What a derived processor hangs over the scene in the way of the directional <paramref name="light"/>,
    /// told in the view space of <paramref name="camera"/>, for the scene's meshes to be shaded by; null for nothing.
    /// Asked for before each view is drawn.</summary>
    protected virtual LightShade? ShadeOf(Light light, Camera camera) => null;

    /// <summary>How many times brighter than it is the light of the frame being drawn is shown.</summary>
    internal float ShownBrighter => MathF.Pow(2f, exposure);

    /// <summary>The lights of the view being drawn - the frame's or an environment capture's face - as its meshes are lit
    /// by them: for what <see cref="DrawIntoScene"/> lights its own way.</summary>
    protected ViewLights ViewLights { get; private set; }

    /// <summary>The environment the view being drawn lights its PBR surfaces by: for what <see cref="DrawIntoScene"/>
    /// lights its own way. One object, written anew for each view: read it while the view is drawn.</summary>
    protected ViewEnvironment ViewEnvironment { get; } = new(MaxCaptures);

    // The lights of the view seen through camera over viewport, listed for each of its clusters by the compute pass, and
    // the environment it is lit by; gives how many lights it has. Outside rendering.
    private int PrepareView(Camera camera, Viewport<float> viewport)
    {
        var frame = (int)(GraphicsDevice.CurrentFrame % (uint)clusterCounts.Length);
        var count = CollectLights(camera, out var directional);
        var lights = GraphicsDevice.UploadFrameData<ClusterLight>(frameLights.AsSpan(0, count));
        SetFrameParameters(camera, viewport, frame, directional, count, lights);
        SetEnvironment(camera);

        // A view drawn before it this frame - a capture's face - has read the lists the pass writes anew.
        GraphicsDevice.BufferBarrier(clusterCounts[frame],
            LightReaders, MemoryAccess.ShaderRead,
            PipelineStages.ComputeShader, MemoryAccess.ShaderWrite);
        GraphicsDevice.BufferBarrier(clusterLists[frame],
            LightReaders, MemoryAccess.ShaderRead,
            PipelineStages.ComputeShader, MemoryAccess.ShaderWrite);
        effect.ForwardPlusAssignLightsPass.Apply();
        GraphicsDevice.Dispatch((ClusterCount + 63) / 64);
        GraphicsDevice.BufferBarrier(clusterCounts[frame],
            PipelineStages.ComputeShader, MemoryAccess.ShaderWrite,
            LightReaders, MemoryAccess.ShaderRead);
        GraphicsDevice.BufferBarrier(clusterLists[frame],
            PipelineStages.ComputeShader, MemoryAccess.ShaderWrite,
            LightReaders, MemoryAccess.ShaderRead);
        return count;
    }

    public override void Draw(AppTime appTime)
    {
        drawnAt = appTime.TotalTime;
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
        seeThroughTaken = false;
        sceneIndex = Scene?.Index;
        cameraPosition = ActiveCamera.WorldPosition;
        ChooseRays();
        try
        {
            foreach (var entity in Entities)
            {
                OnDraw(entity);
            }

            var paletteAddress = GraphicsDevice.UploadFrameData<Matrix4x4F>(palettes.AsSpan(0, paletteMatrices));
            var drawCalls = groupsDrawn.Count + wires.Count + wiresOverBlended.Count + colliders.Count
                            + captureFrames.Count;
            if (tracesRays)
            {
                drawCalls += DrawByRays(paletteAddress);
            }

            // The opaque leave their depth first, so only what is seen of them is shaded - not their backs, nor what they
            // hide of themselves. Nearest first, for those that leave none: the depth test turns away what the nearer
            // hide. The see-through layers are weighted, in any order.
            SortNearestFirst(groupsDrawn);
            UploadInstances(paletteAddress);
            if (!capturing)
            {
                SendRaysAhead(paletteAddress);
            }

            drawCalls += DrawDepth(groupsDrawn);
            DrawGroups(groupsDrawn);
            // The lines go with the opaque surfaces: what is see-through over them dims them as it does those. A
            // see-through surface's own wire goes over it.
            DrawLines(paletteAddress);
            drawCalls += DrawIntoScene();
            drawCalls += DrawSeeThrough();
            DrawWires(wiresOverBlended, paletteAddress);
            if (!capturing)
            {
                DrawCalls = drawCalls;
                if (GathersFrames)
                {
                    DrawMotion();
                }
                else
                {
                    DrawLast();
                }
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
        shadowsCast = 0;
        if (Scene is not { } scene || !scene.Satellites.TryGet<LightManager>(out var lightManager))
        {
            return 0;
        }

        var count = Append(lightManager.DirectionalLights, camera, 0);
        directional = count;
        count = Append(lightManager.PointLights, camera, count);
        return Append(lightManager.SpotLights, camera, count);
    }

    private int Append(IReadOnlyList<Light> lights, Camera camera, int count)
    {
        for (int i = 0; i < lights.Count && count < MaxLights; i++)
        {
            var light = lights[i];
            if (light.IsEnabled && light.Owner is { Visible: true })
            {
                frameLights[count] = light.ToClusterLight(camera);
                frameLights[count].ShadowNumber = NumberShadows(light, camera);
                if (light.Type == LightType.Directional && ShadeOf(light, camera) is { } shade)
                {
                    frameLights[count].Shade = GraphicsDevice.UploadFrameData<LightShade>([shade]);
                    frameLights[count].IsShaded = ClusterLight.InShade;
                }

                GiveShadow(light, ref frameLights[count]);

                count++;
            }
        }

        return count;
    }

    private void SetFrameParameters(Camera camera, Viewport<float> viewport, int frame, int directional, int count, ulong lights)
    {
        var near = Math.Max(camera.ZNear, 1e-3f);
        var far = Math.Max(Math.Min(camera.ZFar, ClusterFar), near * 2);
        var projection = camera.ProjectionMatrix;

        var view = ViewLights = new ViewLights(lights, (uint)count, (uint)directional,
            clusterCounts[frame].GetDeviceAddress(), clusterLists[frame].GetDeviceAddress(),
            new Vector4F(near, far, ClusterSlices / MathF.Log(far / near), MathF.Log(near)),
            new Vector2F(1f / projection.M11, 1f / projection.M22), new Vector2F(projection.M34, projection.M44),
            new Vector4F(viewport.X, viewport.Y, viewport.Width, viewport.Height));
        effect.Lights.SetValue(view.Lights);
        effect.ClusterCounts.SetValue(view.ClusterCounts);
        effect.ClusterLights.SetValue(view.ClusterLights);
        effect.LightCount.SetValue(view.Count);
        effect.DirectionalCount.SetValue(view.DirectionalCount);
        effect.ClusterDepth.SetValue(view.ClusterDepth);
        effect.InverseScale.SetValue(view.InverseScale);
        effect.ClusterW.SetValue(view.ClusterW);
        effect.ViewportRect.SetValue(view.ViewportRect);
        effect.Ambient.SetValue(ambient);
        // Anisotropic, so a surface seen at a slant keeps its detail sharp along it without shimmering across it.
        effect.SampleType.SetResource(SceneSampler(SamplerStates.AnisotropicRepeat));
    }

    // The environment PBR surfaces are lit by: the sky's map - a skybox's at its strength - or a white cube in the
    // ambient light's color.
    private void SetEnvironment(Camera camera)
    {
        var environment = ViewEnvironment;
        environment.Intensity = background.HasSky ? new Vector3F(background.SkyboxStrength) : ambient;
        environment.SkyFromView = Matrix4x4F.Invert(camera.ViewMatrix) * background.SkyFromWorld;
        environment.Irradiance = background.EnvironmentIrradiance;
        environment.Reflection = background.EnvironmentReflection;
        effect.EnvironmentIntensity.SetValue(environment.Intensity);
        effect.SkyFromView.SetValue(environment.SkyFromView);
        effect.EnvironmentIrradiance.SetResource(environment.Irradiance);
        effect.EnvironmentReflection.SetResource(environment.Reflection);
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

        if (highDynamicRange || IsSceneOfOneSample)
        {
            EnterSceneLight();
        }
        else
        {
            ReleaseSmoothing();
            ReleaseSceneColors();
        }

        return true;
    }

    // Leaves the output's frame for the scene's light, cleared to nothing: its alpha is how much the scene covers, which
    // the tone curve lays it over the output's frame by.
    private void EnterSceneLight()
    {
        if (IsSceneOfOneSample)
        {
            EnterSceneOfOneSample();
            return;
        }

        ReleaseSmoothing();
        ReleaseSceneColors();
        EnsureSceneLight(GraphicsDevice.CurrentRenderTarget, GraphicsDevice.MSAALevel);
        sceneLightTarget[0] = sceneLight;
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
        if (smoothing is { IsDrawnInto: true })
        {
            LeaveSceneOfOneSample();
            return;
        }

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
        // The tone curve reads each sample of it; the glow, the resolved copy.
        device.TransitionToShaderRead(sceneLight, everySample: true);
        SpreadGlow();
    }

    private void SpreadGlow()
    {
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
    private void DrawGlowStep(IEffectPass pass, ITexture source, IRenderTarget copy, BlendEquation blend,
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
        toneMapEffect.ToneMapping.SetValue(new Vector4F(ShownBrighter, glowShare, Math.Max(1, copies.Count), 0f));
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
        var showsCollider = ShowColliders || shown == EntityDisplay.Collider;
        if (!capturing && (showsCollider || underSelected) && OutlineWithoutCollider(entity) is { } without)
        {
            colliders.Add((entity, without));
        }

        if (collider == null && !drawsMesh)
        {
            return true;
        }

        var inView = InView(entity, collider);
        if (collider != null && inView && !capturing && collider.ContainsDataFor(ActiveCamera)
            && (collider.DisplayCollider || showsCollider || underSelected && collider.IsEnabled)
            && collider.GetVisualRepresentation() is { } lines)
        {
            colliders.Add((entity, new ColliderOutline(lines, entity.Transform.GetMetadata(ActiveCamera).WorldMatrixF,
                ColliderColor)));
        }

        if (!drawsMesh)
        {
            return true;
        }

        var triangles = TriangleCount(meshData);
        trianglesInScene += triangles;
        // The rays meet what is out of the view too.
        if (!inView && !NeedsTracedScene)
        {
            return true;
        }

        var material = entity.GetComponent<Material>();
        if (capturing)
        {
            if (!IsMaskedOut(material) && material?.AlphaMode != AlphaMode.Blend)
            {
                Enqueue(entity, meshData, material, WorldInCapture(entity), showsMeshlets: false,
                    isMetByRays: false);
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
        var isMet = NeedsTracedScene && shaded && transformation.Computed && CanBeTraced(meshData)
                    && AddForRays(entity, meshData, material, transformation.WorldMatrixF);
        // In a view drawn by rays, what they meet they draw.
        var traced = isMet && tracesRays;
        if (!inView || !shaded && !wired)
        {
            return true;
        }

        if (isMet)
        {
            SeeReflectionsOf(material);
        }

        // A blended surface's wire is drawn after it, not faded with it.
        var blended = shaded && material?.AlphaMode == AlphaMode.Blend;
        trianglesCounted += triangles;
        if (shaded && !traced)
        {
            Enqueue(entity, meshData, material, transformation.WorldMatrixF, showsMeshlets:
                Display == ViewDisplay.Meshlets && shown is EntityDisplay.AsView or EntityDisplay.Inherited, isMet);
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

    // Where the entity stands against the capture's camera: the way from it taken exactly, as for a window's camera,
    // from the pose the window's camera worked out this frame when it has one.
    private Matrix4x4F WorldInCapture(Entity entity) =>
        entity.Transform.GetWorldPose(Window.Camera).RelativeTo(cameraPosition).As<float>();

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

    // Below this alpha none of it is drawn: only a masked material has one.
    private static float AlphaCutoffOf(Material material) =>
        material is { AlphaMode: AlphaMode.Mask } ? material.AlphaCutoff : 0f;

    private static long TriangleCount(MeshData meshData)
    {
        var mesh = meshData.Mesh;
        long corners = mesh.HasIndices ? mesh.Indices.Length : mesh.Points?.Length ?? 0;
        return (meshData.TopologyOverride ?? mesh.MeshTopology) switch
        {
            PrimitiveType.TriangleList => corners / 3,
            PrimitiveType.TriangleStrip or PrimitiveType.TriangleFan => Math.Max(corners - 2, 0),
            _ => 0
        };
    }

    // A skinned mesh bends with its joints first, so its lines are drawn by the skinned pass, one copy with its palette.
    private void DrawWire(in MeshWire wire, ulong paletteAddress)
    {
        var meshData = wire.Data;
        var overShaded = wire.OverShaded;
        var skinned = meshData.RenderMode == MeshRenderMode.Skinned;
        basicEffect.TowardEye.SetValue(overShaded ? WireTowardEye : 0f);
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
            var state = new RenderState(true, CullMode.None, meshData.DepthTestEnabled,
                !overShaded && meshData.DepthWriteEnabled, meshData.TopologyOverride);
            var vertexType = skinned ? meshData.ResolveVertexType() : typeof(MeshVertex);
            geometryCache.GetOrCreate(meshData.Mesh, vertexType).Draw(GraphicsDevice, state);
        }
        finally
        {
            basicEffect.TowardEye.SetValue(0f);
            GraphicsDevice.DepthBiasEnabled = false;
            GraphicsDevice.DepthBiasConstantFactor = 0;
            GraphicsDevice.DepthBiasSlopeFactor = 0;
        }
    }

    private void Enqueue(Entity entity, MeshData meshData, Material material, in Matrix4x4F world, bool showsMeshlets,
        bool isMetByRays)
    {
        var geometry = geometryCache.GetOrCreate(meshData.Mesh, meshData.ResolveVertexType());
        var byMeshlets = CanDrawMeshlets(meshData) && geometry.PrepareMeshlets(GraphicsDevice, meshData.Mesh);
        var colorsMeshlets = showsMeshlets && byMeshlets;
        var skinned = meshData.RenderMode == MeshRenderMode.Skinned;
        var alphaMode = material?.AlphaMode ?? AlphaMode.Opaque;
        var albedo = AlbedoOf(material, alphaMode);
        var alphaCutoff = AlphaCutoffOf(material);
        // A see-through surface goes into the weighted layers, in any order, tested against the depth but not writing
        // it.
        var seeThrough = alphaMode == AlphaMode.Blend;
        var cull = MeshRenderExtensions.CullModeOf(material, world);
        if (colorsMeshlets)
        {
            // Nothing of the surface's own look over the meshlets' colors.
            material = null;
        }

        var textured = LiveTexture(material?.Texture) != null;
        var pass = material?.Lighting == LightingModel.PBR
            ? PBRPassOf(skinned, masked: alphaMode == AlphaMode.Mask, seeThrough)
            : PassOf(skinned, textured, masked: alphaMode == AlphaMode.Mask, seeThrough);
        var (first, count) = skinned ? PaletteOf(entity.GetComponent<Skin>(), world) : default;
        var instance = CopyOf(material, world, albedo, alphaCutoff, first, count);

        var key = new MeshDrawKey(geometry, pass, cull, meshData.DepthTestEnabled,
            !seeThrough && meshData.DepthWriteEnabled, meshData.IsWireFrame, meshData.TopologyOverride, byMeshlets,
            colorsMeshlets, isMetByRays);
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
        group.Owners.Add(entity);
        // The world is the eye's own: its translation is how far the copy's origin is.
        group.NearestSquared = Math.Min(group.NearestSquared,
            world.M41 * world.M41 + world.M42 * world.M42 + world.M43 * world.M43);
    }

    // A copy as the shaders read it, with its joints' place in the palettes when it has any.
    private MeshInstance CopyOf(Material material, in Matrix4x4F world, Vector4F albedo, float alphaCutoff,
        uint firstJoint, uint jointCount)
    {
        var physical = material?.Lighting == LightingModel.PBR;
        var emissive = IndexOf(LiveTexture(material?.EmissiveTexture));
        var maps = physical
            ? new MaterialMapIndices(IndexOf(LiveTexture(material.MetallicRoughnessTexture)),
                IndexOf(LiveTexture(material.NormalTexture)), IndexOf(LiveTexture(material.OcclusionTexture)), emissive)
            : MaterialMapIndices.None with { Emissive = emissive };
        var surface = material == null
            ? default
            : new Vector4F(material.MetallicFactor, material.RoughnessFactor, material.NormalScale,
                material.OcclusionStrength);
        var emission = material == null
            ? default
            : material.Emission with { W = physical && material.IsNormalMapInObjectSpace ? 1 : 0 };
        return new MeshInstance(world, albedo, firstJoint, jointCount, IndexOf(LiveTexture(material?.Texture)),
            alphaCutoff, emission, surface, maps);
    }

    private bool CanDrawMeshlets(MeshData data) =>
        UsesMeshShaders && !castingShadows && CanUseMeshShaders(GraphicsDevice.MainDevice)
        && data is { RenderMode: not MeshRenderMode.Skinned, IsWireFrame: false, TopologyOverride: null };

    private uint IndexOf(ITexture texture) =>
        texture == null ? MeshInstance.NoMap : GraphicsDevice.MainDevice.DescriptorManager.TextureIndex(texture);

    private static ITexture LiveTexture(ITexture texture) => texture is { IsDisposed: false } ? texture : null;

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

    // The depth of the opaque surfaces that write it whole, which their shading is then tested against. Gives the calls
    // made.
    private int DrawDepth(List<MeshDrawGroup> drawn)
    {
        var calls = 0;
        foreach (var group in drawn)
        {
            var key = group.Key;
            if (!key.DepthTest || !key.DepthWrite || DepthPassOf(key.Pass) is not { } pass)
            {
                continue;
            }

            DrawGroup(group, pass);
            calls++;
        }

        return calls;
    }

    // The pass that leaves the depth of what the opaque pass draws; none for a masked one, whose texture cuts holes in it.
    private IEffectPass DepthPassOf(IEffectPass pass)
    {
        if (pass == effect.PBROpaquePass || pass == effect.ForwardPlusColoredPass || pass == effect.ForwardPlusTexturedPass)
        {
            return effect.ForwardPlusDepthPass;
        }

        return pass == effect.PBRSkinnedOpaquePass || pass == effect.ForwardPlusSkinnedColoredPass
               || pass == effect.ForwardPlusSkinnedTexturedPass
            ? effect.ForwardPlusSkinnedDepthPass
            : null;
    }

    private void DrawGroups(List<MeshDrawGroup> drawn)
    {
        foreach (var group in drawn)
        {
            DrawGroup(group, group.Key.Pass);
        }
    }

    // All its copies by the pass, or by the meshlets' one that draws the same.
    private void DrawGroup(MeshDrawGroup group, IEffectPass pass)
    {
        tracedLight?.GiveTo(group.Key.IsMetByRays);
        if (group.Key.ByMeshlets)
        {
            DrawMeshlets(group, MeshletPassOf(pass));
            return;
        }

        effect.InstanceBase.SetValue(group.First);
        pass.Apply();
        group.Key.Geometry.Draw(GraphicsDevice, group.Key.State, (uint)group.Instances.Count);
    }

    private void DrawMeshlets(MeshDrawGroup group, IEffectPass pass)
    {
        var geometry = group.Key.Geometry;
        var meshlets = geometry.Meshlets;
        effect.Meshlets.SetValue(meshlets.MeshletsAddress);
        effect.MeshletVertices.SetValue(meshlets.VerticesAddress);
        effect.MeshletTriangles.SetValue(meshlets.TrianglesAddress);
        effect.VertexData.SetValue(geometry.VertexBuffer.GetDeviceAddress());
        effect.MeshletCount.SetValue(meshlets.Count);
        effect.CulledTurn.SetValue(CulledTurnOf(group.Key.CullMode));
        effect.ColorsMeshlets.SetValue(group.Key.ColorsMeshlets ? 1u : 0u);
        RunMeshletTasks(group, pass);
        // Once a frame: not for the depth too.
        if (countsFrame && pass != effect.ForwardPlusMeshletDepthPass)
        {
            meshletCounter.AddTested((long)meshlets.Count * group.Instances.Count);
            effect.DrawnMeshlets.SetValue(meshletCounter.Address);
            RunMeshletTasks(group, effect.ForwardPlusCountMeshletsPass);
        }
    }

    private void RunMeshletTasks(MeshDrawGroup group, IEffectPass pass)
    {
        var meshlets = group.Key.Geometry.Meshlets;
        var copies = (uint)group.Instances.Count;
        for (var drawn = 0u; drawn < copies; drawn += meshlets.MostCopies)
        {
            effect.InstanceBase.SetValue(group.First + drawn);
            pass.Apply();
            group.Key.State.Apply(GraphicsDevice, FillMode.Solid);
            GraphicsDevice.DrawMeshTasks(meshlets.Tasks, Math.Min(copies - drawn, meshlets.MostCopies));
        }
    }

    // Which way the triangles a mesh shader's pass leaves out turn on the screen: 1 clockwise, -1 the other, 0 none do.
    private float CulledTurnOf(CullMode culled)
    {
        var front = GraphicsDevice.FrontFace == WindingOrder.Clockwise ? 1f : -1f;
        return culled switch
        {
            CullMode.Front => front,
            CullMode.Back => -front,
            _ => 0f
        };
    }

    // The pass that draws by meshlets what the given one draws by vertices.
    private IEffectPass MeshletPassOf(IEffectPass pass)
    {
        if (pass == effect.ForwardPlusDepthPass)
            return effect.ForwardPlusMeshletDepthPass;
        if (pass == effect.ForwardPlusColoredPass)
            return effect.ForwardPlusMeshletColoredPass;
        if (pass == effect.ForwardPlusTexturedPass)
            return effect.ForwardPlusMeshletTexturedPass;
        if (pass == effect.ForwardPlusMaskedTexturedPass)
            return effect.ForwardPlusMeshletMaskedTexturedPass;
        if (pass == effect.ForwardPlusWeightedColoredPass)
            return effect.ForwardPlusMeshletWeightedColoredPass;
        if (pass == effect.ForwardPlusWeightedTexturedPass)
            return effect.ForwardPlusMeshletWeightedTexturedPass;
        if (pass == effect.PBROpaquePass)
            return effect.PBRMeshletOpaquePass;
        return pass == effect.PBRMaskedPass ? effect.PBRMeshletMaskedPass : effect.PBRMeshletWeightedPass;
    }

    // The see-through surfaces, in any order, into the weighted layers - beside the frame, tested against its depth -
    // then their average laid over the frame as much as they cover it. Gives the calls made.
    private int DrawSeeThrough()
    {
        if (weightedGroups.Count > 0 && !seeThroughTaken)
        {
            DrawSeeThroughLayers();
            Composite();
        }

        return weightedGroups.Count;
    }

    private void DrawSeeThroughLayers()
    {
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
            PixelFormat.R16G16B16A16_SFLOAT, TextureUsage.Sampled, TextureLayout.ColorTarget, "See-through sums");
        weightedCoverage = GraphicsDevice.CreateRenderTarget(frame.Width, frame.Height, samples,
            PixelFormat.R16G16_SFLOAT, TextureUsage.Sampled, TextureLayout.ColorTarget, "See-through coverage");
    }

    // Each by the device that made it, which may no longer be the processor's.
    private void ReleaseWeightedLayers()
    {
        foreach (var layer in (ReadOnlySpan<IRenderTarget>)[weightedSums, weightedCoverage])
        {
            if (layer is { IsDisposed: false })
                layer.GraphicsDevice.AddToDeferDisposeQueue(layer);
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

        foreach (var (entity, outline) in colliders)
        {
            DrawCollider(entity, outline);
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
        wires.Clear();
        wiresOverBlended.Clear();
        colliders.Clear();
        captureFrames.Clear();
        tracedScene?.ForgetCopies();
    }

    private void Recycle(List<MeshDrawGroup> recycled)
    {
        foreach (var group in recycled)
        {
            group.Instances.Clear();
            group.Owners.Clear();
            group.Key = default;
            group.NearestSquared = float.MaxValue;
            spareGroups.Push(group);
        }

        recycled.Clear();
    }

    // The stencil value what covers a collider is marked with, a new one each collider: what an earlier one marked does
    // not cover it.
    private byte colliderMark;

    // What is hidden of the outline first, dimmed, through the entity's OWN meshes only - a ground's collider under the
    // ground's coarser mesh, a car's under its body - never through anything else standing in front of it; then what is
    // seen of it, in its own color. A collider with no mesh of its own to be hidden by shows only what is seen of it.
    private void DrawCollider(Entity entity, ColliderOutline outline)
    {
        var geometry = geometryCache.GetOrCreate(outline.Mesh, typeof(MeshVertex));
        basicEffect.Wvp.SetValue(outline.World * ActiveCamera.ViewProjectionMatrix);
        // In front of the surface it lies on - a ground's collider on the ground's mesh - not in and out of it.
        basicEffect.TowardEye.SetValue(ColliderTowardEye);
        try
        {
            FindCoveringParts(entity);
            if (coveringParts.Count > 0)
            {
                DrawHiddenLines(geometry, outline);
            }

            basicEffect.MeshColor.SetValue(GraphicsDevice.CurrentRenderTarget.ToTargetColorSpace(outline.Color));
            basicEffect.BasicColoredPass.Apply();
            geometry.Draw(GraphicsDevice, RenderState.Default);
        }
        finally
        {
            basicEffect.TowardEye.SetValue(0f);
        }
    }

    // The parts whose meshes cover a collider: its entity and the parts under it, as a model's under its root, down to one
    // with a collider of its own; only meshes drawn where they stand - a skin bends its mesh past what the plain pass places.
    private readonly List<Entity> coveringParts = [];
    private readonly Stack<Entity> coveringSearch = new();

    private void FindCoveringParts(Entity entity)
    {
        coveringParts.Clear();
        coveringSearch.Clear();
        coveringSearch.Push(entity);
        while (coveringSearch.Count > 0)
        {
            var current = coveringSearch.Pop();
            if (current != entity && current.GetComponent<Collider>() != null)
            {
                continue;
            }

            if (current.GetComponent<MeshData>() is { Mesh: not null, IsEnabled: true, IsDrawn: true } data
                && data.RenderMode != MeshRenderMode.Skinned && !data.IsWireFrame
                && current.Transform.GetMetadata(ActiveCamera).Computed)
            {
                coveringParts.Add(current);
            }

            foreach (var part in current.Dependencies.AsSpan())
            {
                coveringSearch.Push(part);
            }
        }
    }

    // The stencil is marked where the covering parts are the nearest thing drawn - pushed toward the eye as the
    // outline is, so they are not lost to their own depth - and the hidden lines are drawn there alone.
    private void DrawHiddenLines(RenderGeometry lines, ColliderOutline outline)
    {
        var colorMask = GraphicsDevice.ColorComponentFlags;
        colliderMark = (byte)(colliderMark == byte.MaxValue ? 1 : colliderMark + 1);
        try
        {
            GraphicsDevice.StencilTestEnabled = true;
            GraphicsDevice.StencilReference = colliderMark;
            GraphicsDevice.StencilCompareOp = CompareFunction.Always;
            GraphicsDevice.StencilPassOp = StencilOperation.Replace;
            GraphicsDevice.StencilWriteMask = 0xFF;
            GraphicsDevice.ColorComponentFlags = 0;
            foreach (var part in coveringParts)
            {
                basicEffect.Wvp.SetValue(part.Transform.GetMetadata(ActiveCamera).WorldMatrixF * ActiveCamera.ViewProjectionMatrix);
                basicEffect.BasicColoredPass.Apply();
                geometryCache.GetOrCreate(part.GetComponent<MeshData>().Mesh, typeof(MeshVertex)).Draw(GraphicsDevice, CoveringMark);
            }

            GraphicsDevice.StencilCompareOp = CompareFunction.Equal;
            GraphicsDevice.StencilPassOp = StencilOperation.Unchanged;
            GraphicsDevice.StencilWriteMask = 0;
            GraphicsDevice.ColorComponentFlags = colorMask;
            basicEffect.Wvp.SetValue(outline.World * ActiveCamera.ViewProjectionMatrix);
            basicEffect.MeshColor.SetValue(GraphicsDevice.CurrentRenderTarget.ToTargetColorSpace(outline.Color * HiddenLineShare));
            basicEffect.BasicColoredPass.Apply();
            lines.Draw(GraphicsDevice, HiddenLines);
        }
        finally
        {
            GraphicsDevice.StencilTestEnabled = false;
            GraphicsDevice.ColorComponentFlags = colorMask;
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
        if (LiveTexture(material.Texture) != null)
        {
            return material.IsTextureTinted
                ? new Vector4F(diffuse.X, diffuse.Y, diffuse.Z, alpha)
                : new Vector4F(1, 1, 1, alpha);
        }

        var color = diffuse.X + diffuse.Y + diffuse.Z > 0 ? new Vector3F(diffuse.X, diffuse.Y, diffuse.Z) : UntexturedColor;
        return new Vector4F(color, alpha);
    }

    protected override void ReleaseDeviceResources()
    {
        ReleaseWeightedLayers();
        ReleaseSceneLight();
        ReleaseSceneColors();
        ReleaseSmoothing();
        ReleaseCaptures();
        ReleaseShadowMaps();
        toneMapEffect?.Dispose();
        geometryCache?.Dispose();
        particles?.Dispose();
        visualEffects?.Dispose();
        tracedLight?.Dispose();
        effect?.Dispose();
        basicEffect?.Dispose();
        meshletCounter?.Dispose();
        rayTracedView?.Dispose();
        tracedScene?.Dispose();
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
        meshletCounter = null;
        rayTracedView = null;
        tracedLight = null;
        tracedScene = null;
        countsFrame = false;
        tracesRays = false;
        sendsRaysAhead = false;
        base.ReleaseDeviceResources();
    }
}
