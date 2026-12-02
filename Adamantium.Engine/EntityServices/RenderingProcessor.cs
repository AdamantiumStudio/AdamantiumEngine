using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.Multiverse.Payloads;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.EntityServices;

public class RenderingProcessor : EntityProcessor<RenderingService>, IDisposable
{
    private const ColorComponentFlagBits AllChannels = ColorComponentFlagBits.RBit | ColorComponentFlagBits.GBit
                                                       | ColorComponentFlagBits.BBit | ColorComponentFlagBits.ABit;

    private readonly IRenderTarget[] sideTarget = new IRenderTarget[1];
    private readonly IRenderTarget[] returnTarget = new IRenderTarget[1];
    // The frames left for targets beside them, the last left on top, with what is given back on return.
    private readonly Stack<(IRenderTarget Target, Color ClearColor, ColorComponentFlagBits Channels)> leftFrames = new();
    private Viewport[] keptViewports = [];
    private Rect2D[] keptScissors = [];

    protected IGraphicsDeviceService GraphicsDeviceService;
    protected IGraphicsDevice GraphicsDevice { get; set; }
    protected EntityWorld EntityWorld { get; set; }

    protected IAssetService Assets { get; set; }
    protected UniverseOutput Window { get; set; }

    protected InputWormhole InputManager => Window.Input;

    protected SpriteBatch SpriteBatch { get; set; }

    protected Camera ActiveCamera { get; set; }
    protected bool ShowDebugOutput { get; set; }

    /// <summary>The scene the processor's output shows - the one scene it works with; null for none.</summary>
    public Scene Scene => Window?.Scene;

    /// <summary>The roots of <see cref="Scene"/>; none without one.</summary>
    public IReadOnlyList<Entity> Entities => (IReadOnlyList<Entity>)Scene?.RootEntities ?? [];

    public RenderingProcessor()
    {
    }

    protected override void OnAttached()
    {
        Initialize();
    }

    protected override void OnDetached()
    {
        Dispose();
    }

    protected void Initialize()
    {
        EntityWorld = AssociatedService.EntityWorld;
        GraphicsDeviceService = AssociatedService.GraphicsDeviceService;
        GraphicsDevice = AssociatedService.GraphicsDevice;
        Assets = EntityWorld.Satellites.Get<IAssetService>();
        Window = AssociatedService.Window;
        CreateDeviceResources();
    }

    /// <summary>Makes what this processor draws with on the current device, on attach and on every device change - not
    /// the lifecycle's LoadContent, which a device change never repeats.</summary>
    protected virtual void CreateDeviceResources()
    {

    }

    internal void OnOutputDeviceChanged()
    {
        GraphicsDevice = AssociatedService.GraphicsDevice;
        CreateDeviceResources();
    }

    protected virtual void OnDeviceChangeBegin()
    {
        SpriteBatch?.Dispose();
    }

    public override void EndDraw()
    {
        Window.CopyOutput(GraphicsDevice);
    }

    protected virtual void OnDeviceChangeEnd()
    {
        SpriteBatch = new SpriteBatch(GraphicsDevice, 25000);
    }

    /// <summary>One triangle over the whole target drawn into by <paramref name="pass"/>, blended so, neither tested
    /// against depth nor writing it; <paramref name="instances"/> of it for a pass that sends each into a layer of its
    /// own. The device's drawing state is as it was after.</summary>
    protected void DrawOverTarget(IEffectPass pass, ColorBlendEquationEXT blendEquation, uint instances = 1)
    {
        var device = GraphicsDevice;
        var blend = device.ColorBlendEquation;
        var vertexTypes = device.VertexTypes;
        var topology = device.PrimitiveTopology;
        var polygonMode = device.PolygonMode;
        var cullMode = device.CullMode;
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        device.ColorBlendEquation = blendEquation;
        device.VertexType = null;
        device.PrimitiveTopology = PrimitiveTopology.TriangleList;
        device.PolygonMode = PolygonMode.Fill;
        device.CullMode = CullModeFlagBits.None;
        device.DepthTestEnabled = false;
        device.DepthWriteEnable = false;
        try
        {
            pass.Apply();
            device.Draw(3, instances);
        }
        finally
        {
            device.ColorBlendEquation = blend;
            device.SetVertexTypes(vertexTypes);
            device.PrimitiveTopology = topology;
            device.PolygonMode = polygonMode;
            device.CullMode = cullMode;
            device.DepthTestEnabled = depthTest;
            device.DepthWriteEnable = depthWrite;
        }
    }

    /// <summary><paramref name="pass"/> over the whole of <paramref name="target"/>, beside the frame - without depth or
    /// samples, the frame's rendering suspended already - replacing what it holds or, <paramref name="adding"/>, blended
    /// over it; then <paramref name="target"/> is left to be read, and the device's target, depth, samples, viewport and
    /// scissor are as they were. For a frame of one target: the device tells its current one only.</summary>
    protected void DrawInto(IRenderTarget target, IEffectPass pass, ColorBlendEquationEXT blendEquation, bool adding)
    {
        var device = GraphicsDevice;
        var output = device.CurrentRenderTarget;
        var depth = device.CurrentDepthStencilBuffer;
        var samples = device.MSAALevel;
        var clearColor = device.ClearColor;
        Keep(device.CurrentViewports, ref keptViewports);
        Keep(device.CurrentScissors, ref keptScissors);
        if (adding)
        {
            device.TransitionToBlend(target);
        }
        else
        {
            device.TransitionToRenderTarget(target);
        }

        sideTarget[0] = target;
        device.SetRenderTargets(sideTarget);
        device.SetDepthBuffer(null);
        device.MSAALevel = MSAALevel.None;
        device.ClearColor = Colors.Transparent;
        device.SetViewports(new Viewport
            { X = 0, Y = 0, Width = target.Width, Height = target.Height, MinDepth = 0, MaxDepth = 1 });
        device.SetScissors(new Rect2D
            { Offset = new Offset2D(), Extent = new Extent2D { Width = target.Width, Height = target.Height } });
        device.BeginRendering(device.CurrentCommandBuffer, continueRendering: adding);
        try
        {
            DrawOverTarget(pass, blendEquation);
        }
        finally
        {
            device.SuspendRendering();
            device.TransitionToShaderRead(target);
            returnTarget[0] = output;
            device.SetRenderTargets(output != null ? returnTarget : []);
            device.SetDepthBuffer(depth);
            device.MSAALevel = samples;
            device.ClearColor = clearColor;
            device.SetViewports(keptViewports);
            device.SetScissors(keptScissors);
        }
    }

    /// <summary>Leaves the frame drawn into for <paramref name="targets"/> beside it, keeping its depth: they are cleared
    /// to nothing, every channel of them written, and drawn into until <see cref="ReturnToFrame"/>. A frame left so may
    /// be left again. For a frame of one target: the device tells its current one only, which is what comes back.
    /// </summary>
    protected void LeaveFrameFor(IRenderTarget[] targets)
    {
        var device = GraphicsDevice;
        leftFrames.Push((device.CurrentRenderTarget, device.ClearColor, device.ColorComponentFlags));
        device.SuspendRendering();
        try
        {
            device.PreserveDepthBetweenPasses();
            foreach (var target in targets)
            {
                device.TransitionToRenderTarget(target);
            }

            device.SetRenderTargets(targets);
            device.ClearColor = Colors.Transparent;
            device.ColorComponentFlags = AllChannels;
            device.BeginRendering(device.CurrentCommandBuffer, keepDepth: true);
        }
        catch
        {
            ReturnToFrame();
            throw;
        }
    }

    /// <summary>Back to the frame <see cref="LeaveFrameFor"/> left - the targets beside it suspended already, its depth
    /// as they left it - with its clear color and channels as they were, its rendering resumed.</summary>
    protected void ReturnToFrame()
    {
        var device = GraphicsDevice;
        var (frame, clearColor, channels) = leftFrames.Pop();
        device.PreserveDepthBetweenPasses();
        device.ColorComponentFlags = channels;
        device.ClearColor = clearColor;
        returnTarget[0] = frame;
        device.SetRenderTargets(returnTarget);
        device.ResumeRendering();
    }

    // A copy of what the device holds now, in an array kept for it: the device refills its own in place.
    private static void Keep<T>(ReadOnlySpan<T> current, ref T[] kept)
    {
        if (kept.Length != current.Length)
        {
            kept = new T[current.Length];
        }

        current.CopyTo(kept);
    }

    public void Dispose()
    {
    }
}