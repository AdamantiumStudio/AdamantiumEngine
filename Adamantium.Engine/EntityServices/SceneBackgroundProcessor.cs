using System;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Rendering;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Serilog;

namespace Adamantium.Engine.EntityServices;

/// <summary>
/// The very first thing in an output's frame: the <see cref="Adamantium.ECS.Components.Skybox"/> of the scene a
/// <see cref="ForwardPlusRenderingProcessor"/> draws, behind everything else - an editor's ground grid too, which lies
/// over it - and the scene's environment map the PBR surfaces are lit by, drawn from the skybox by the first view that
/// needs it. A skybox naming an asset gets its cube loaded here. The scene's processor attaches it beside itself.
/// </summary>
public sealed class SceneBackgroundProcessor : RenderingProcessor
{
    // A cube file is laid out as every tool makes one: +Y up, +X right, +Z ahead. The engine's up is -Y, its right and
    // ahead the same: only the height goes the other way.
    internal static readonly Matrix4x4F CubeFromSky = new(1f, 0f, 0f, 0f, 0f, -1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f);

    private readonly ForwardPlusRenderingProcessor scene;
    private SkyboxEffect effect;
    private TextureCube white;
    private Scene shownScene;
    private EnvironmentMap map;
    private ITexture refused;
    private ITexture irradiance;
    private ITexture reflection;
    // The cube being loaded for a skybox, from the asset it named then; the asset last that did not load, asked for
    // again on another device or scene.
    private Task<Texture> loading;
    private Skybox loadingFor;
    private string loadingAsset;
    private string failedAsset;
    // Whether the scene shown was told to have more than one skybox.
    private bool toldOfSeveral;

    internal SceneBackgroundProcessor(ForwardPlusRenderingProcessor scene)
    {
        this.scene = scene;
    }

    /// <summary>Before every other processor of the frame.</summary>
    public override int Order => int.MinValue;

    /// <summary>The scene's skybox this frame: none without one, with one that is not a cube, or once the scene has no
    /// environment map - removed, or its universe stopped.</summary>
    internal ITexture Skybox { get; private set; }

    /// <summary>How bright the skybox is this frame, as a background and as a light.</summary>
    internal float SkyboxStrength { get; private set; }

    /// <summary>From the world's turn to the skybox's, its entity's turned back: what a direction in the world looks up
    /// in its cubes.</summary>
    internal Matrix4x4F SkyFromWorld { get; private set; } = Matrix4x4F.Identity;

    /// <summary>The light round each direction from the skybox; a white cube without one.</summary>
    internal ITexture EnvironmentIrradiance => irradiance ?? white;

    /// <summary>What the skybox mirrors along each direction at each roughness; a white cube without one.</summary>
    internal ITexture EnvironmentReflection => reflection ?? white;

    protected override void CreateDeviceResources()
    {
        ReleaseDeviceResources();
        effect = new SkyboxEffect(GraphicsDevice);
        white = TextureCube.OfColor(GraphicsDevice, new Vector4F(1f, 1f, 1f, 1f));
        base.CreateDeviceResources();
    }

    protected override void OnDetached()
    {
        ReleaseDeviceResources();
        base.OnDetached();
    }

    /// <summary>Takes the scene's environment map for the frame being recorded, before its pass: drawn in it when this
    /// view is the first to need it, else waited for.</summary>
    public override void PreRender()
    {
        // Another scene, or the first frame on another device.
        if (!ReferenceEquals(Scene, shownScene))
        {
            shownScene = Scene;
            map = shownScene?.Satellites.GetOrAdd(() => new EnvironmentMap(shownScene));
            failedAsset = null;
            toldOfSeveral = false;
        }

        var shown = ShownSkybox();
        if (shown != null)
        {
            LoadCubeOf(shown);
        }

        SkyboxStrength = shown?.Strength ?? 1;
        SkyFromWorld = shown != null ? SkyFromWorldOf(shown.Owner) : Matrix4x4F.Identity;
        var skybox = IsCube(shown?.Texture) ? shown.Texture : null;
        irradiance = null;
        reflection = null;
        if (skybox != null && map != null && map.Take(GraphicsDevice, skybox, out irradiance, out reflection))
        {
            DrawEnvironmentMap(skybox, irradiance, reflection);
        }
        else if (skybox == null)
        {
            map?.Clear();
        }

        // A scene removed, or its universe stopped, has no map to light by: drawn as without a skybox.
        Skybox = irradiance != null ? skybox : null;
    }

    /// <summary>Opens the scene's frame - its high dynamic range target, when it has one - then draws the skybox over the
    /// whole of it, in its color space. Nothing for a scene not drawn this frame.</summary>
    public override void Draw(AppTime appTime)
    {
        if (!scene.BeginFrame() || Window.Camera is not { } camera)
        {
            return;
        }

        DrawSky(camera);
    }

    /// <summary>The skybox over the whole of the target being drawn, as <paramref name="camera"/> sees it, in the
    /// target's color space; nothing without one.</summary>
    internal void DrawSky(Camera camera)
    {
        if (Skybox == null)
        {
            return;
        }

        var projection = camera.ProjectionMatrix;
        effect.Skybox.SetResource(Skybox);
        effect.SkyboxSampler.SetResource(SamplerStates.LinearClampToEdge);
        effect.LinearColorSpace.SetValue(GraphicsDevice.CurrentRenderTarget.SupportsLinearColorSpace() ? 1u : 0u);
        effect.SkyboxStrength.SetValue(SkyboxStrength);
        effect.SkyFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix) * SkyFromWorld);
        effect.InverseScale.SetValue(new Vector2F(1f / projection.M11, 1f / projection.M22));
        effect.FlatView.SetValue(projection.M44 > 0f ? 1u : 0u);
        DrawOverTarget(effect.SkyboxBackgroundPass, ColorBlendEquations.Opaque);
    }

    // The scene's processor hands the frame on; drawn behind it, nothing is copied out here.
    public override void EndDraw()
    {
    }

    /// <summary>The cubes PBR surfaces take light from, drawn from a <paramref name="source"/> cube - the skybox, or what
    /// an environment capture took: the light round each normal, then what each level's roughness mirrors. Outside
    /// rendering.</summary>
    internal void DrawEnvironmentMap(ITexture source, ITexture irradianceCube, ITexture reflectionCube)
    {
        effect.Skybox.SetResource(source);
        effect.SkyboxSampler.SetResource(SamplerStates.LinearClampToEdge);
        effect.Roughness.SetValue(0f);
        effect.FaceStep.SetValue(1f / irradianceCube.Width);
        DrawIntoLevel(irradianceCube, 0, effect.SkyboxIrradiancePass);
        var levels = Math.Max(1u, reflectionCube.Info.SubresourceRange.LevelCount);
        for (var level = 0u; level < levels; level++)
        {
            effect.Roughness.SetValue(level / (float)Math.Max(1u, levels - 1));
            effect.FaceStep.SetValue(1f / Math.Max(1u, reflectionCube.Width >> (int)level));
            DrawIntoLevel(reflectionCube, level, effect.SkyboxReflectionPass);
        }
    }

    // Every face of one level of a cube at once, an instance a face, the level then left to be read. Before the frame's
    // pass, which sets its own viewport after.
    private void DrawIntoLevel(ITexture cube, uint level, IEffectPass pass)
    {
        var device = GraphicsDevice;
        var commands = device.CurrentCommandBuffer;
        var width = Math.Max(1u, cube.Width >> (int)level);
        var height = Math.Max(1u, cube.Height >> (int)level);
        device.InsertImageMemoryBarrier(commands, cube, AccessFlagBits2.ShaderReadBit, AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
            PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, level, 1);
        var samples = device.MSAALevel;
        device.MSAALevel = MSAALevel.None;
        device.SetViewports(new Viewport { X = 0, Y = 0, Width = width, Height = height, MinDepth = 0, MaxDepth = 1 });
        device.SetScissors(new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = width, Height = height } });
        device.BeginRendering(cube, level);
        try
        {
            DrawOverTarget(pass, ColorBlendEquations.Opaque, Math.Max(1u, cube.Info.SubresourceRange.LayerCount));
        }
        finally
        {
            device.SuspendRendering();
            device.MSAALevel = samples;
            device.InsertImageMemoryBarrier(commands, cube, AccessFlagBits2.ColorAttachmentWriteBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit, level, 1);
        }
    }

    // The scene's enabled skybox, on an entity enabled in its tree - of several, the first its index holds, told once;
    // none without a scene.
    private Skybox ShownSkybox()
    {
        if (Scene is not { } shownBy)
        {
            return null;
        }

        Skybox first = null;
        foreach (var skybox in shownBy.Components.Of<Skybox>())
        {
            if (!skybox.IsEnabled)
            {
                continue;
            }

            if (first == null)
            {
                first = skybox;
                continue;
            }

            if (!toldOfSeveral)
            {
                toldOfSeveral = true;
                Log.Logger.Warning("The scene has more than one skybox enabled; it shows one of them, {Name}'s",
                    first.Owner?.Name);
            }

            break;
        }

        return first;
    }

    // The skybox's cube loaded from the asset it names when it has none - named anew, or taken by a lost device - and
    // set on it once loaded, if it names the same asset still. An asset that does not load is told once and not asked
    // for again until another is named.
    private void LoadCubeOf(Skybox skybox)
    {
        if (loading != null)
        {
            if (!loading.IsCompleted)
            {
                return;
            }

            TakeLoaded();
        }

        var asset = skybox.TexturePath;
        if (string.IsNullOrEmpty(asset) || skybox.Texture is { IsDisposed: false } || asset == failedAsset)
        {
            return;
        }

        loadingFor = skybox;
        loadingAsset = asset;
        loading = Assets.LoadAsync<Texture>(asset, TextureLoadOptions.Colors);
        // Kept by the assets already - another view loaded it, say: drawn this frame.
        if (loading.IsCompleted)
        {
            TakeLoaded();
        }
    }

    private void TakeLoaded()
    {
        var loaded = loading;
        loading = null;
        if (loaded.IsCompletedSuccessfully)
        {
            if (loadingFor.TexturePath == loadingAsset && loadingFor.Texture is null or { IsDisposed: true })
            {
                loadingFor.Texture = loaded.Result;
            }
        }
        else if (loadingAsset != failedAsset)
        {
            failedAsset = loadingAsset;
            Log.Logger.Error(loaded.Exception?.GetBaseException(), "The skybox {Asset} did not load", loadingAsset);
        }

        loadingFor = null;
    }

    // The world's turn back to the skybox's: its entity's turn through every parent, undone, then into the cube file's
    // layout. Scale and place do not turn a direction.
    private static Matrix4x4F SkyFromWorldOf(Entity entity)
    {
        var turn = Matrix4x4F.Identity;
        for (var each = entity; each != null; each = each.Owner)
        {
            turn *= each.Transform.GetRotationMatrixF();
        }

        return Matrix4x4F.Transpose(turn) * CubeFromSky;
    }

    // A skybox is a cube; any other texture is told once and drawn as none, as is one its device took with it.
    private bool IsCube(ITexture texture)
    {
        if (texture == null || texture.IsDisposed)
        {
            return false;
        }

        if (texture.Info.ViewType == ImageViewType.Cube)
        {
            return true;
        }

        if (!ReferenceEquals(texture, refused))
        {
            refused = texture;
            Log.Logger.Warning("The skybox {Name} is not a cube; the scene is drawn without one", texture.Name);
        }

        return false;
    }

    // The effect and the white cube - by the device that made it, which may no longer be the processor's; the environment
    // map stays with its scene.
    private void ReleaseDeviceResources()
    {
        effect?.Dispose();
        if (white is { IsDisposed: false })
        {
            white.GraphicsDevice.AddToDeferDisposeQueue(white);
        }

        effect = null;
        white = null;
        shownScene = null;
        map = null;
    }
}
