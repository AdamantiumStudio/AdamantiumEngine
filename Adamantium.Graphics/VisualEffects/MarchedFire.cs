using System;
using Adamantium.Core;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.VisualEffects;

// The box is drawn with both its faces and no vertex buffer; the pixel shader marches each ray through it.
internal sealed class MarchedFire : DisposableObject, IVolumetricFire
{
    private const uint CubeVertices = 36;
    private const float TimeWrap = 3600f;
    private const float NearMargin = 0.5f;

    private readonly IGraphicsDevice device;
    private readonly VolumetricFireEffect effect;
    private readonly ITexture noise;
    private float time;

    public MarchedFire(IGraphicsDevice device, IVolumetricFireSettings settings)
    {
        this.device = device;
        Settings = settings;
        effect = ToDispose(new VolumetricFireEffect(device));
        noise = ToDispose(NoiseVolume.Make(device));
    }

    public IVolumetricFireSettings Settings { get; set; }

    public void Step(float deltaTime)
    {
        // Wrapped, so a float still tells one frame from the next after hours; the noise jumps once an hour.
        time = (time + Math.Max(deltaTime, 0f)) % TimeWrap;
    }

    public int Draw(Matrix4x4F world, Matrix4x4F viewProjection)
    {
        var settings = Settings;
        var size = Vector3F.Max(settings.Size, new Vector3F(0.01f));
        // Standing on its place, as a fire on the ground does: the box's foot, its +Y face, is the entity's place.
        var box = Matrix4x4.CreateTranslation(0f, -0.5f, 0f) * Matrix4x4.CreateScale(size) * world;
        // In meters as seen, the entity's own scale with it: the noise and how much it hides are measured in these.
        var seen = size * new Vector3F(
            new Vector3F(world.M11, world.M12, world.M13).Length(),
            new Vector3F(world.M21, world.M22, world.M23).Length(),
            new Vector3F(world.M31, world.M32, world.M33).Length());
        var camera = Vector3F.TransformCoordinate(Vector3F.Zero, Matrix4x4F.Invert(box));
        // Counted inside a little before the eye is: so near a face, the near plane may cut that face away.
        var reach = new Vector3F(0.5f) + new Vector3F(NearMargin) / seen;
        var inside = MathF.Abs(camera.X) < reach.X && MathF.Abs(camera.Y) < reach.Y && MathF.Abs(camera.Z) < reach.Z;
        effect.World.SetValue(box);
        effect.ViewProjection.SetValue(viewProjection);
        effect.Camera.SetValue(camera);
        effect.Inside.SetValue(inside ? 1u : 0u);
        effect.Size.SetValue(seen);
        effect.Time.SetValue(time);
        effect.RiseSpeed.SetValue(settings.RiseSpeed);
        effect.NoiseScale.SetValue(Math.Max(settings.NoiseScale, 0.01f));
        effect.Detail.SetValue((uint)Math.Clamp(settings.Detail, 1, 8));
        effect.Turbulence.SetValue(Math.Max(settings.Turbulence, 0f));
        effect.Brightness.SetValue(Math.Max(settings.Brightness, 0f));
        effect.Seed.SetValue(settings.Seed);
        effect.NoiseVolume.SetResource(noise);
        effect.NoiseSampler.SetResource(SamplerStates.LinearRepeat);

        // What the draw sets is given back after it, so what is drawn next finds the device as it left it.
        var vertexType = device.VertexType;
        var topology = device.PrimitiveTopology;
        var cullMode = device.CullMode;
        var blend = device.ColorBlendEquation;
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        device.VertexType = null;
        device.PrimitiveTopology = PrimitiveTopology.TriangleList;
        device.CullMode = CullModeFlagBits.None;
        device.ColorBlendEquation = ColorBlendEquations.Sum;
        // The eye inside, only the far faces are seen: a surface within the box would hide the whole fire behind it.
        device.DepthTestEnabled = !inside;
        device.DepthWriteEnable = false;
        try
        {
            effect.FireDrawPass.Apply();
            device.Draw(CubeVertices, 1);
            return 1;
        }
        finally
        {
            device.VertexType = vertexType;
            device.PrimitiveTopology = topology;
            device.CullMode = cullMode;
            device.ColorBlendEquation = blend;
            device.DepthTestEnabled = depthTest;
            device.DepthWriteEnable = depthWrite;
        }
    }
}
