using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>What the scene's passes beside the frame share: a picture drawn over a whole target, and the layouts a target
/// goes through between being drawn and being read.</summary>
internal static class FrameDrawing
{
    /// <summary>One triangle over the whole target by the pass, blended so, neither tested nor writing depth.</summary>
    public static void DrawOverTarget(IGraphicsDevice device, IEffectPass pass, ColorBlendEquationEXT blendEquation)
    {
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
            device.Draw(3, 1);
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

    /// <summary>A picture with neither depth nor samples drawn whole by one pass, which replaces or is added to what it
    /// holds; left to be read. <paramref name="targets"/> is a one-element array to hand the device.</summary>
    public static void DrawPicture(IGraphicsDevice device, IEffectPass pass, IRenderTarget target, ColorBlendEquationEXT blend,
        bool adding, IRenderTarget[] targets)
    {
        if (adding)
        {
            PrepareToAddTo(device, target);
        }
        else
        {
            PrepareToDraw(device, target);
        }

        targets[0] = target;
        device.SetRenderTargets(targets);
        device.SetViewports(new Viewport { X = 0, Y = 0, Width = target.Width, Height = target.Height, MinDepth = 0, MaxDepth = 1 });
        device.SetScissors(new Rect2D
        {
            Offset = new Offset2D(), Extent = new Extent2D { Width = target.Width, Height = target.Height }
        });
        device.BeginRendering(device.CurrentCommandBuffer, continueRendering: adding);
        try
        {
            DrawOverTarget(device, pass, blend);
        }
        finally
        {
            device.SuspendRendering();
            PrepareToRead(device, target);
        }
    }

    /// <summary>What a layer held last frame - read by what laid it over - is cleared: whatever layout it was left in goes.
    /// </summary>
    public static void PrepareToDraw(IGraphicsDevice device, IRenderTarget layer)
    {
        var commands = device.CurrentCommandBuffer;
        device.InsertImageMemoryBarrier(commands, layer, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.ColorAttachmentWriteBit, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
            PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit);
        if (!ReferenceEquals(layer.ResolveTexture, layer))
        {
            device.InsertImageMemoryBarrier(commands, layer.ResolveTexture, AccessFlagBits2.ShaderReadBit,
                AccessFlagBits2.ColorAttachmentWriteBit, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
                PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
                PipelineStageFlagBits2.ColorAttachmentOutputBit);
        }
    }

    public static void PrepareToRead(IGraphicsDevice device, IRenderTarget layer)
    {
        device.InsertImageMemoryBarrier(device.CurrentCommandBuffer, layer.ResolveTexture,
            AccessFlagBits2.ColorAttachmentWriteBit, AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal,
            ImageLayout.ShaderReadOnlyOptimal, PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.FragmentShaderBit);
    }

    /// <summary>A copy read by the step before, written again over what it holds.</summary>
    public static void PrepareToAddTo(IGraphicsDevice device, IRenderTarget layer)
    {
        device.InsertImageMemoryBarrier(device.CurrentCommandBuffer, layer, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.ColorAttachmentReadBit | AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.ColorAttachmentOptimal, PipelineStageFlagBits2.FragmentShaderBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit);
    }

    /// <summary>The depth one pass wrote, seen by the next that loads it: passes are not ordered by themselves.</summary>
    public static void KeepDepthForNextPass(IGraphicsDevice device)
    {
        if (device.CurrentDepthStencilBuffer is not { } depth)
            return;

        const PipelineStageFlagBits2 depthTests =
            PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit;
        device.InsertImageMemoryBarrier(device.CurrentCommandBuffer, depth,
            AccessFlagBits2.DepthStencilAttachmentWriteBit,
            AccessFlagBits2.DepthStencilAttachmentReadBit | AccessFlagBits2.DepthStencilAttachmentWriteBit,
            ImageLayout.DepthStencilAttachmentOptimal, ImageLayout.DepthStencilAttachmentOptimal, depthTests, depthTests);
    }
}
