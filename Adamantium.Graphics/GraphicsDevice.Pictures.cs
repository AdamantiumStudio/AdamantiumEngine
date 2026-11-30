using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

// The passes that draw a picture over a whole target rather than meshes, and the layouts a target goes through between
// being drawn and being read.
public partial class GraphicsDevice
{
    private readonly IRenderTarget[] _pictureTargets = new IRenderTarget[1];

    public void DrawOverTarget(IEffectPass pass, ColorBlendEquationEXT blendEquation)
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
            Draw(3, 1);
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

    public void DrawPicture(IEffectPass pass, IRenderTarget target, ColorBlendEquationEXT blend, bool adding)
    {
        if (adding)
        {
            PrepareToAddTo(target);
        }
        else
        {
            PrepareToDraw(target);
        }

        _pictureTargets[0] = target;
        SetRenderTargets(_pictureTargets);
        SetViewports(new Viewport { X = 0, Y = 0, Width = target.Width, Height = target.Height, MinDepth = 0, MaxDepth = 1 });
        SetScissors(new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = target.Width, Height = target.Height } });
        BeginRendering(CurrentCommandBuffer, continueRendering: adding);
        try
        {
            DrawOverTarget(pass, blend);
        }
        finally
        {
            SuspendRendering();
            PrepareToRead(target);
        }
    }

    public void PrepareToDraw(IRenderTarget target)
    {
        var commands = CurrentCommandBuffer;
        InsertImageMemoryBarrier(commands, target, AccessFlagBits2.ShaderReadBit, AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
            PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit);
        if (!ReferenceEquals(target.ResolveTexture, target))
        {
            InsertImageMemoryBarrier(commands, target.ResolveTexture, AccessFlagBits2.ShaderReadBit,
                AccessFlagBits2.ColorAttachmentWriteBit, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
                PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
                PipelineStageFlagBits2.ColorAttachmentOutputBit);
        }
    }

    public void PrepareToRead(IRenderTarget target)
    {
        InsertImageMemoryBarrier(CurrentCommandBuffer, target.ResolveTexture, AccessFlagBits2.ColorAttachmentWriteBit,
            AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit);
    }

    public void PrepareToAddTo(IRenderTarget target)
    {
        InsertImageMemoryBarrier(CurrentCommandBuffer, target, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.ColorAttachmentReadBit | AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.ColorAttachmentOptimal, PipelineStageFlagBits2.FragmentShaderBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit);
    }

    public void KeepDepthForNextPass()
    {
        if (CurrentDepthStencilBuffer is not { } depth)
        {
            return;
        }

        const PipelineStageFlagBits2 depthTests =
            PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit;
        InsertImageMemoryBarrier(CurrentCommandBuffer, depth, AccessFlagBits2.DepthStencilAttachmentWriteBit,
            AccessFlagBits2.DepthStencilAttachmentReadBit | AccessFlagBits2.DepthStencilAttachmentWriteBit,
            ImageLayout.DepthStencilAttachmentOptimal, ImageLayout.DepthStencilAttachmentOptimal, depthTests, depthTests);
    }
}
