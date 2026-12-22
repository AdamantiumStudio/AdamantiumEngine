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

namespace Adamantium.Engine.EntityServices;

public class RenderingProcessor : EntityProcessor<RenderingService>, IDisposable
{
    private const ColorWriteMask AllChannels = ColorWriteMask.All;

    private readonly IRenderTarget[] returnTarget = new IRenderTarget[1];
    // The frames left for targets beside them, the last left on top, with what is given back on return.
    private readonly Stack<(IRenderTarget Target, Color ClearColor, ColorWriteMask Channels)> leftFrames = new();

    protected IGraphicsDeviceService GraphicsDeviceService;
    protected IGraphicsDevice GraphicsDevice { get; set; }
    protected EntityWorld EntityWorld { get; set; }

    protected IAssetService Assets { get; set; }
    protected UniverseOutput Window { get; set; }

    protected InputWormhole InputManager => Window.Input;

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

    /// <summary>Lets go of what <see cref="CreateDeviceResources"/> made, while the device it was made on is still alive;
    /// nothing is drawn until it is made again.</summary>
    protected virtual void ReleaseDeviceResources()
    {
    }

    internal void OnOutputDeviceChanging()
    {
        ReleaseDeviceResources();
    }

    internal void OnOutputDeviceChanged()
    {
        GraphicsDevice = AssociatedService.GraphicsDevice;
        CreateDeviceResources();
    }

    public override void EndDraw()
    {
        Window.CopyOutput(GraphicsDevice);
    }

    /// <summary>See <see cref="OverTargetDrawing.DrawOverTarget"/>, on the processor's device.</summary>
    protected void DrawOverTarget(IEffectPass pass, BlendEquation blendEquation, uint instances = 1) =>
        GraphicsDevice.DrawOverTarget(pass, blendEquation, instances);

    /// <summary><paramref name="pass"/> over the whole of <paramref name="target"/>, without depth, replacing what it holds or, <paramref name="adding"/>, blended over it, then left to be read.</summary>
    protected void DrawInto(IRenderTarget target, IEffectPass pass, BlendEquation blendEquation, bool adding)
    {
        var device = GraphicsDevice;
        device.BeginRendering(new RenderingDescription
        {
            Colors = new ReadOnlySpan<IRenderTarget>(in target),
            ColorLoad = adding ? LoadAction.Load : LoadAction.Clear,
            ClearColor = Colors.Transparent,
        });
        try
        {
            device.SetViewports(new Viewport<float>(0, 0, target.Width, target.Height, 0, 1));
            device.SetScissors(new Rectangle<int>(0, 0, (int)target.Width, (int)target.Height));
            DrawOverTarget(pass, blendEquation);
        }
        finally
        {
            device.EndRendering();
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
            device.BeginRendering(keepDepth: true);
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
        device.ColorComponentFlags = channels;
        device.ClearColor = clearColor;
        returnTarget[0] = frame;
        device.SetRenderTargets(returnTarget);
        device.ResumeRendering();
    }

    public void Dispose()
    {
    }
}