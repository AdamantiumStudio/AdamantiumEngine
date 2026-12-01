using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Rendering;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Serilog;

namespace Adamantium.Engine.EntityServices;

/// <summary>
/// The very first thing in an output's frame: the skybox of the scene a <see cref="ForwardPlusRenderingProcessor"/> draws,
/// behind everything else - an editor's ground grid too, which lies over it - and the scene's environment map the PBR
/// surfaces are lit by, drawn from the skybox by the first view that needs it. The scene's processor attaches it beside
/// itself.
/// </summary>
public sealed class SceneBackgroundProcessor : RenderingProcessor
{
    private readonly ForwardPlusRenderingProcessor scene;
    private SkyboxEffect effect;
    private TextureCube white;
    private Scene shownScene;
    private EnvironmentMap map;
    private ITexture refused;
    private ITexture irradiance;
    private ITexture reflection;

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
        var environment = Scene?.Environment;
        SkyboxStrength = environment?.SkyboxStrength ?? 1;
        if (!ReferenceEquals(Scene, shownScene))
        {
            shownScene = Scene;
            map = shownScene?.Satellites.GetOrAdd(() => new EnvironmentMap(shownScene));
        }

        var skybox = IsCube(environment?.Skybox) ? environment.Skybox : null;
        irradiance = null;
        reflection = null;
        if (skybox != null && map != null && map.Take(GraphicsDevice, skybox, out irradiance, out reflection))
        {
            DrawEnvironmentMap(skybox);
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
        if (!scene.BeginFrame() || Skybox == null || Window.Camera is not { } camera)
        {
            return;
        }

        var projection = camera.ProjectionMatrix;
        effect.Skybox.SetResource(Skybox);
        effect.SkyboxSampler.SetResource(SamplerStates.LinearClampToEdge);
        effect.LinearColorSpace.SetValue(GraphicsDevice.CurrentRenderTarget.SupportsLinearColorSpace() ? 1u : 0u);
        effect.SkyboxStrength.SetValue(SkyboxStrength);
        effect.WorldFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        effect.InverseScale.SetValue(new Vector2F(1f / projection.M11, 1f / projection.M22));
        effect.FlatView.SetValue(projection.M44 > 0f ? 1u : 0u);
        DrawOverTarget(effect.SkyboxBackgroundPass, ColorBlendEquations.Opaque);
    }

    // The scene's processor hands the frame on; drawn behind it, nothing is copied out here.
    public override void EndDraw()
    {
    }

    // The environment map's cubes drawn from the skybox: the light round each normal, then what each level's roughness
    // mirrors.
    private void DrawEnvironmentMap(ITexture skybox)
    {
        effect.Skybox.SetResource(skybox);
        effect.SkyboxSampler.SetResource(SamplerStates.LinearClampToEdge);
        effect.Roughness.SetValue(0f);
        effect.FaceStep.SetValue(1f / irradiance.Width);
        DrawIntoLevel(irradiance, 0, effect.SkyboxIrradiancePass);
        var levels = Math.Max(1u, reflection.Info.SubresourceRange.LevelCount);
        for (var level = 0u; level < levels; level++)
        {
            effect.Roughness.SetValue(level / (float)Math.Max(1u, levels - 1));
            effect.FaceStep.SetValue(1f / Math.Max(1u, reflection.Width >> (int)level));
            DrawIntoLevel(reflection, level, effect.SkyboxReflectionPass);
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
