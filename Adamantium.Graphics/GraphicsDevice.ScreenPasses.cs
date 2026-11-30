using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

// Screen passes: a shader drawn over a whole target by one triangle, rather than meshes.
public partial class GraphicsDevice
{
    private readonly IRenderTarget[] _screenPassTargets = new IRenderTarget[1];

    public void DrawScreenTriangle(IEffectPass pass, ColorBlendEquationEXT blendEquation) =>
        DrawScreenTriangle(pass, blendEquation, 1);

    public void DrawScreenPass(IEffectPass pass, IRenderTarget target, ColorBlendEquationEXT blend, bool adding)
    {
        if (adding)
        {
            TransitionToBlend(target);
        }
        else
        {
            TransitionToRenderTarget(target);
        }

        _screenPassTargets[0] = target;
        SetRenderTargets(_screenPassTargets);
        SetViewports(new Viewport { X = 0, Y = 0, Width = target.Width, Height = target.Height, MinDepth = 0, MaxDepth = 1 });
        SetScissors(new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = target.Width, Height = target.Height } });
        BeginRendering(CurrentCommandBuffer, continueRendering: adding);
        try
        {
            DrawScreenTriangle(pass, blend);
        }
        finally
        {
            SuspendRendering();
            TransitionToShaderRead(target);
        }
    }

    public void DrawScreenPass(IEffectPass pass, ITexture target, uint level)
    {
        RefuseWhileIssuingAside(nameof(DrawScreenPass));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, Math.Max(1u, target.Info.SubresourceRange.LevelCount));
        var layers = Math.Max(1u, target.Info.SubresourceRange.LayerCount);
        var width = Math.Max(1u, target.Width >> (int)level);
        var height = Math.Max(1u, target.Height >> (int)level);
        var commands = CurrentCommandBuffer;
        InsertImageMemoryBarrier(commands, target, AccessFlagBits2.ShaderReadBit, AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
            PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, level, 1);
        var levelAttachment = new RenderingAttachmentInfo
        {
            ImageView = target.GetLevelView(level),
            ImageLayout = ImageLayout.ColorAttachmentOptimal,
            LoadOp = AttachmentLoadOp.DontCare,
            StoreOp = AttachmentStoreOp.Store
        };
        var samples = MSAALevel;
        MSAALevel = MSAALevel.None;
        SetViewports(new Viewport { X = 0, Y = 0, Width = width, Height = height, MinDepth = 0, MaxDepth = 1 });
        SetScissors(new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = width, Height = height } });
        // Every layer at once: the vertex shader sends each instance into its own.
        BeginRendering(commands, [levelAttachment], null, width, height, layers);
        try
        {
            DrawScreenTriangle(pass, ColorBlendEquations.Opaque, layers);
        }
        finally
        {
            commands.EndRendering();
            MSAALevel = samples;
            InsertImageMemoryBarrier(commands, target, AccessFlagBits2.ColorAttachmentWriteBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit, level, 1);
        }
    }

    // The pass's triangle over the target once an instance: once for a target, once a layer for every layer at once.
    private void DrawScreenTriangle(IEffectPass pass, ColorBlendEquationEXT blendEquation, uint instances)
    {
        var blend = ColorBlendEquation;
        var vertexTypes = VertexTypes;
        var topology = PrimitiveTopology;
        var polygonMode = PolygonMode;
        var cullMode = CullMode;
        var depthTest = DepthTestEnabled;
        var depthWrite = DepthWriteEnable;
        ColorBlendEquation = blendEquation;
        VertexType = null;
        PrimitiveTopology = PrimitiveTopology.TriangleList;
        PolygonMode = PolygonMode.Fill;
        CullMode = CullModeFlagBits.None;
        DepthTestEnabled = false;
        DepthWriteEnable = false;
        try
        {
            pass.Apply();
            Draw(3, instances);
        }
        finally
        {
            ColorBlendEquation = blend;
            SetVertexTypes(vertexTypes);
            PrimitiveTopology = topology;
            PolygonMode = polygonMode;
            CullMode = cullMode;
            DepthTestEnabled = depthTest;
            DepthWriteEnable = depthWrite;
        }
    }
}
