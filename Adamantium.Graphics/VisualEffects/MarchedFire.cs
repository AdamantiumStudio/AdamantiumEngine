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

    private readonly IGraphicsDevice device;
    private readonly VolumetricFireEffect effect;
    private float time;

    public MarchedFire(IGraphicsDevice device, IVolumetricFireSettings settings)
    {
        this.device = device;
        Settings = settings;
        effect = ToDispose(new VolumetricFireEffect(device));
    }

    public IVolumetricFireSettings Settings { get; set; }

    public void Step(float deltaTime)
    {
        time += Math.Max(deltaTime, 0f);
    }

    public void Draw(Matrix4x4F world, Matrix4x4F view, Matrix4x4F viewProjection)
    {
        var settings = Settings;
        var size = Vector3F.Max(settings.Size, new Vector3F(0.01f));
        var box = Matrix4x4.CreateScale(size) * world;
        var camera = Vector3F.TransformCoordinate(Vector3F.Zero, Matrix4x4F.Invert(box));
        var inside = MathF.Abs(camera.X) < 0.5f && MathF.Abs(camera.Y) < 0.5f && MathF.Abs(camera.Z) < 0.5f;
        effect.World.SetValue(box);
        effect.ViewProjection.SetValue(viewProjection);
        effect.Camera.SetValue(camera);
        effect.Size.SetValue(size);
        effect.Time.SetValue(time);
        effect.RiseSpeed.SetValue(settings.RiseSpeed);
        effect.NoiseScale.SetValue(Math.Max(settings.NoiseScale, 0.01f));
        effect.Detail.SetValue((uint)Math.Clamp(settings.Detail, 1, 8));
        effect.Turbulence.SetValue(Math.Max(settings.Turbulence, 0f));
        effect.Brightness.SetValue(Math.Max(settings.Brightness, 0f));
        effect.Seed.SetValue(settings.Seed);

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
