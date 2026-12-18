using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.VisualEffects;

// Each strike grows a channel on the CPU and lays it in a buffer of its own; the strike's timing is uniforms only.
internal sealed class StruckLightning : DisposableObject, ILightning
{
    private const uint SegmentBytes = 48;
    private const uint RibbonVertices = 6;
    // In seconds: how long the leader takes down the channel, how far apart the strokes fall, how fast each fades.
    private const float LeaderTime = 0.08f;
    private const float StrokeGap = 0.07f;
    private const float StrokeFade = 0.03f;

    private readonly IGraphicsDevice device;
    private readonly LightningEffect effect;
    private readonly Random random;
    private readonly LightningChannel channel;
    private readonly List<LightningSegment> grown = [];
    private readonly List<float> strokeTimes = [];
    private Buffer segments;
    private int segmentCount;
    private float sinceStrike;
    private float untilStrike;
    private bool striking = true;

    public StruckLightning(IGraphicsDevice device, ILightningSettings settings)
    {
        this.device = device;
        Settings = settings;
        effect = ToDispose(new LightningEffect(device));
        random = new Random((int)settings.Seed);
        channel = new LightningChannel(random);
    }

    public ILightningSettings Settings { get; set; }

    public void Strike()
    {
        striking = true;
    }

    public void Step(float deltaTime)
    {
        sinceStrike += Math.Max(deltaTime, 0f);
        if (striking || sinceStrike >= untilStrike)
        {
            GrowStrike();
        }
    }

    public void Draw(Matrix4x4F world, Matrix4x4F view, Matrix4x4F viewProjection)
    {
        var stroke = StrokeLight();
        if (segmentCount == 0 || sinceStrike >= LeaderTime && stroke < 0.003f)
        {
            return;
        }

        var settings = Settings;
        effect.Segments.SetValue(segments.GetDeviceAddress());
        effect.World.SetValue(world);
        effect.ViewProjection.SetValue(viewProjection);
        effect.Forward.SetValue(new Vector3F(view.M13, view.M23, view.M33));
        effect.Color.SetValue(settings.Color);
        effect.Brightness.SetValue(Math.Max(settings.Brightness, 0f));
        effect.Leader.SetValue(sinceStrike / LeaderTime);
        effect.Stroke.SetValue(stroke);
        effect.Glow.SetValue(Math.Max(settings.Glow, 1f));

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
        device.DepthTestEnabled = true;
        device.DepthWriteEnable = false;
        try
        {
            effect.LightningDrawPass.Apply();
            device.Draw(RibbonVertices, (uint)segmentCount);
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

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Release();
        }

        base.Dispose(disposeManagedResources);
    }

    // A new channel and rhythm of strokes, the next strike set a while away about the interval.
    private void GrowStrike()
    {
        striking = false;
        sinceStrike = 0;
        untilStrike = Math.Max(Settings.Interval, 0.2f) * (0.6f + random.NextSingle() * 0.8f);
        strokeTimes.Clear();
        var at = 0f;
        for (var i = 0; i < Math.Clamp(Settings.Strokes, 1, 8); i++)
        {
            strokeTimes.Add(at);
            at += StrokeGap * (0.6f + random.NextSingle() * 0.8f);
        }

        grown.Clear();
        channel.Grow(Settings, grown);
        Release();
        segmentCount = grown.Count;
        if (segmentCount == 0)
        {
            return;
        }

        segments = Buffer.New(device, (ulong)segmentCount * SegmentBytes,
            BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress);
        segments.SetDataAside(grown.ToArray());
    }

    // How bright the return strokes light the channel now: each flashing as it falls and fading fast, the later weaker.
    private float StrokeLight()
    {
        var since = sinceStrike - LeaderTime;
        if (since < 0)
        {
            return 0;
        }

        var light = 0f;
        for (var i = 0; i < strokeTimes.Count; i++)
        {
            var after = since - strokeTimes[i];
            if (after >= 0)
            {
                light = Math.Max(light, MathF.Pow(0.75f, i) * MathF.Exp(-after / StrokeFade));
            }
        }

        return light;
    }

    // Frames still in flight may read it: the device lets it go once those are done.
    private void Release()
    {
        if (segments != null)
        {
            device.MainDevice.RetireResource(segments);
            segments = null;
        }

        segmentCount = 0;
    }
}
