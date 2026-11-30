using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.FX;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Serilog;

namespace Adamantium.Engine.Rendering;

/// <summary>Draws a scene's skybox for a view: behind everything, and as the light of its <see cref="EnvironmentMap"/>;
/// without one the PBR surfaces read a white cube in the ambient light's color.</summary>
internal sealed class SkyboxRenderer : IDisposable
{
    private readonly IGraphicsDevice device;
    private readonly SkyboxEffect effect;
    private readonly TextureCube white;
    private Scene shownScene;
    private EnvironmentMap map;
    private ITexture refused;
    private ITexture skybox;
    private ITexture irradiance;
    private ITexture reflection;

    public SkyboxRenderer(IGraphicsDevice device)
    {
        this.device = device;
        effect = new SkyboxEffect(device);
        white = TextureCube.OfColor(device, new Vector4F(1f, 1f, 1f, 1f));
    }

    /// <summary>Takes the environment map of <paramref name="sceneSkybox"/> for the frame being recorded, before its
    /// pass: made in it when this view is the first to need it, else waited for. None without a scene or a skybox, or
    /// with a skybox that is not a cube.</summary>
    public void Prepare(Scene scene, ITexture sceneSkybox)
    {
        if (!ReferenceEquals(scene, shownScene))
        {
            shownScene = scene;
            map = scene?.Satellites.GetOrAdd(() => new EnvironmentMap(scene));
        }

        skybox = IsCube(sceneSkybox) ? sceneSkybox : null;
        irradiance = null;
        reflection = null;
        if (skybox != null)
        {
            map?.Take(device, effect, skybox, out irradiance, out reflection);
        }
        else
        {
            map?.Clear();
        }

        // A scene removed, or its universe stopped, has no map to light by: drawn as without a skybox.
        if (irradiance == null)
        {
            skybox = null;
        }
    }

    /// <summary>Tells a PBR effect the environment it is lit by: the skybox's map at its strength once made, else a white
    /// cube in the ambient light's color.</summary>
    public void SetParameters(Effect target, float strength, Vector3F ambient, Camera camera)
    {
        var parameters = target.Parameters;
        parameters["EnvironmentIntensity"].SetValue(skybox != null ? new Vector3F(strength) : ambient);
        parameters["WorldFromView"].SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        parameters["EnvironmentIrradiance"].SetResource(irradiance ?? white);
        parameters["EnvironmentReflection"].SetResource(reflection ?? white);
        parameters["environmentSampler"].SetResource(SamplerStates.LinearClampToEdge);
    }

    /// <summary>The skybox over the whole of the frame drawn into, before anything else: its light into a linear frame,
    /// as the screen shows it into any other. Nothing without a skybox.</summary>
    public void DrawBackground(float strength, Camera camera, bool linearFrame)
    {
        if (skybox == null)
        {
            return;
        }

        var projection = camera.ProjectionMatrix;
        effect.Skybox.SetResource(skybox);
        effect.SkyboxSampler.SetResource(SamplerStates.LinearClampToEdge);
        effect.LinearFrame.SetValue(linearFrame ? 1u : 0u);
        effect.SkyboxStrength.SetValue(strength);
        effect.WorldFromView.SetValue(Matrix4x4F.Invert(camera.ViewMatrix));
        effect.InverseScale.SetValue(new Vector2F(1f / projection.M11, 1f / projection.M22));
        effect.FlatView.SetValue(projection.M44 > 0f ? 1u : 0u);
        device.DrawScreenTriangle(effect.SkyboxBackgroundPass, ColorBlendEquations.Opaque);
    }

    /// <summary>Lets go of the effect and the white cube; the environment map stays with its scene.</summary>
    public void Dispose()
    {
        shownScene = null;
        map = null;
        effect.Dispose();
        device.AddToDeferDisposeQueue(white);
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
}
