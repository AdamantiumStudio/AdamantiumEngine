using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

// Drawing into a texture in the middle of the frame, and copying between textures: the barriers, the pass suspended and
// resumed, and the state given back are the device's, so whoever draws asks for what is wanted, not how. A pass left for
// a copy or a drawing into a texture opens again only as the next draw needs it, so work between two draws shares one
// suspension.
internal partial class VulkanGraphicsDevice
{
    private readonly List<SuspendedDrawing> _drawingInto = [];
    private int _drawingIntoDepth;
    private bool _renderingOpen;
    private bool _resumePending;
    private ITexture _levelTexture;
    private uint _level;

    public void BeginRenderingInto(IRenderTarget color, IDepthStencilBuffer depth, Color? clear, NativePoint? origin = null)
    {
        RefuseWhileIssuingAside(nameof(BeginRenderingInto));
        ArgumentNullException.ThrowIfNull(color);
        var drawing = SuspendForDrawingInto(color);
        try
        {
            OpenDrawingInto(color, depth, clear, origin, drawing);
        }
        catch
        {
            UndoDrawingInto(drawing);
            throw;
        }
    }

    public void BeginRenderingInto(ITexture target, uint level)
    {
        RefuseWhileIssuingAside(nameof(BeginRenderingInto));
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, Math.Max(1u, target.Info.SubresourceRange.LevelCount));
        var view = target.GetLevelView(level);
        var drawing = SuspendForDrawingInto(null);
        try
        {
            RecordImageMemoryBarrier(CurrentCommandBuffer, target, AccessFlagBits2.ShaderReadBit,
                AccessFlagBits2.ColorAttachmentWriteBit, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
                PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, level, 1);
            _levelTexture = target;
            _level = level;
            SetDepthBuffer(null);
            MSAALevel = MSAALevel.None;
            DrawOverWhole(Math.Max(1u, target.Width >> (int)level), Math.Max(1u, target.Height >> (int)level));
            BeginLevelRendering(view, AttachmentLoadOp.DontCare);
        }
        catch
        {
            UndoDrawingInto(drawing);
            throw;
        }
    }

    public void EndRenderingInto()
    {
        RefuseWhileIssuingAside(nameof(EndRenderingInto));
        if (_drawingIntoDepth == 0)
        {
            throw new InvalidOperationException("No drawing into a texture is open.");
        }

        var drawn = _drawingInto[--_drawingIntoDepth];
        SuspendRendering();
        if (_levelTexture != null)
        {
            RecordImageMemoryBarrier(CurrentCommandBuffer, _levelTexture, AccessFlagBits2.ColorAttachmentWriteBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit, _level, 1);
        }
        else
        {
            TransitionToShaderRead(drawn.Own[0]);
        }

        GiveBack(drawn);
    }

    private void OpenDrawingInto(IRenderTarget color, IDepthStencilBuffer depth, Color? clear, NativePoint? origin,
        SuspendedDrawing drawing)
    {
        var commands = CurrentCommandBuffer;
        var cleared = clear.HasValue;
        if (cleared)
        {
            TransitionToRenderTarget(color);
        }
        else if (!ReferenceEquals(color.ResolveTexture, color))
        {
            // Its samples kept as they were left; what they resolve into is written anew as the rendering ends.
            RecordImageMemoryBarrier(commands, color, AccessFlagBits2.ColorAttachmentWriteBit,
                AccessFlagBits2.ColorAttachmentReadBit | AccessFlagBits2.ColorAttachmentWriteBit,
                ImageLayout.ColorAttachmentOptimal, ImageLayout.ColorAttachmentOptimal,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
            RecordImageMemoryBarrier(commands, color.ResolveTexture, AccessFlagBits2.ShaderReadBit,
                AccessFlagBits2.ColorAttachmentWriteBit, ImageLayout.ShaderReadOnlyOptimal, ImageLayout.ColorAttachmentOptimal,
                PipelineStageFlagBits2.FragmentShaderBit, PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
        }
        else
        {
            RecordImageMemoryBarrier(commands, color, AccessFlagBits2.ShaderReadBit,
                AccessFlagBits2.ColorAttachmentReadBit | AccessFlagBits2.ColorAttachmentWriteBit,
                ImageLayout.ShaderReadOnlyOptimal, ImageLayout.ColorAttachmentOptimal,
                PipelineStageFlagBits2.FragmentShaderBit, PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
        }

        if (depth != null)
        {
            const PipelineStageFlagBits2 depthTests =
                PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit;
            RecordImageMemoryBarrier(commands, depth, AccessFlagBits2.DepthStencilAttachmentWriteBit,
                AccessFlagBits2.DepthStencilAttachmentReadBit | AccessFlagBits2.DepthStencilAttachmentWriteBit,
                cleared ? ImageLayout.Undefined : ImageLayout.DepthStencilAttachmentOptimal,
                ImageLayout.DepthStencilAttachmentOptimal, depthTests, depthTests, 0, ~0U);
        }

        SetRenderTargets(drawing.Own);
        SetDepthBuffer(depth);
        if (cleared)
        {
            ClearColor = clear.Value;
        }

        MSAALevel = color.MSAALevel;
        if (origin is { } corner)
        {
            TargetOrigin = corner;
        }
        else
        {
            DrawOverWhole(color.Width, color.Height);
        }

        BeginRendering(continueRendering: !cleared);
    }

    private void UndoDrawingInto(SuspendedDrawing drawing)
    {
        SuspendRendering();
        _drawingIntoDepth--;
        GiveBack(drawing);
    }

    private void GiveBack(SuspendedDrawing drawn)
    {
        SetRenderTargets(drawn.Targets ?? []);
        SetDepthBuffer(drawn.Depth);
        ClearColor = drawn.Clear;
        MSAALevel = drawn.Samples;
        TargetOrigin = drawn.Origin;
        if (drawn.Viewports.Length == 0)
        {
            viewportsArray = [];
        }
        else
        {
            SetViewports(drawn.Viewports);
        }

        if (drawn.Scissors.Length == 0)
        {
            scissorsArray = [];
        }
        else
        {
            SetScissors(drawn.Scissors);
        }

        _levelTexture = drawn.LevelTexture;
        _level = drawn.Level;
        _resumePending = drawn.PassWasOpen;
        drawn.LetGo();
    }

    public void CopyRegion(ITexture source, Rectangle<int> from, ITexture target, Rectangle<int> into, TextureFilter filter)
    {
        RefuseWhileIssuingAside(nameof(CopyRegion));
        LeaveRenderingForTransfers();
        var commands = CurrentCommandBuffer;
        RecordImageMemoryBarrier(commands, source, AccessFlagBits2.ColorAttachmentWriteBit, AccessFlagBits2.TransferReadBit,
            ImageLayout.ColorAttachmentOptimal, ImageLayout.TransferSrcOptimal, PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.AllTransferBit, 0, ~0U);
        RecordImageMemoryBarrier(commands, target, AccessFlagBits2.ShaderReadBit, AccessFlagBits2.TransferWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferDstOptimal, PipelineStageFlagBits2.FragmentShaderBit,
            PipelineStageFlagBits2.AllTransferBit, 0, 1);
        RecordBlit(commands, source, from, target, into, (Filter)filter);
        RecordImageMemoryBarrier(commands, target, AccessFlagBits2.TransferWriteBit, AccessFlagBits2.ShaderReadBit,
            ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, PipelineStageFlagBits2.AllTransferBit,
            PipelineStageFlagBits2.FragmentShaderBit, 0, 1);
        target.Layout = TextureLayout.ShaderRead;
        RecordImageMemoryBarrier(commands, source, AccessFlagBits2.TransferReadBit, AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.TransferSrcOptimal, ImageLayout.ColorAttachmentOptimal, PipelineStageFlagBits2.AllTransferBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
    }

    public void BlitImage(ITexture source, ITexture target)
    {
        RefuseWhileIssuingAside(nameof(BlitImage));
        LeaveRenderingForTransfers();
        var commands = CurrentCommandBuffer;
        RecordImageMemoryBarrier(commands, source, AccessFlagBits2.ColorAttachmentWriteBit, AccessFlagBits2.TransferReadBit,
            (ImageLayout)source.Layout, ImageLayout.TransferSrcOptimal, PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.AllTransferBit, 0, ~0U);

        // The source stages match the image-available wait, or the transition could run before the presentation engine
        // releases the image.
        RecordImageMemoryBarrier(commands, target, AccessFlagBits2.None, AccessFlagBits2.TransferWriteBit,
            ImageLayout.Undefined, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.ColorAttachmentOutputBit | PipelineStageFlagBits2.AllTransferBit,
            PipelineStageFlagBits2.AllTransferBit, 0, ~0U);
        RecordBlit(commands, source, new Rectangle<int>(0, 0, (int)source.Width, (int)source.Height), target,
            new Rectangle<int>(0, 0, (int)target.Width, (int)target.Height), Filter.Linear);
        RecordImageMemoryBarrier(commands, source, AccessFlagBits2.TransferReadBit, AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.TransferSrcOptimal, ImageLayout.ColorAttachmentOptimal, PipelineStageFlagBits2.AllTransferBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
    }

    public void FillMipmaps(ITexture texture)
    {
        RefuseWhileIssuingAside(nameof(FillMipmaps));
        var range = texture.Info.SubresourceRange;
        if (range.LevelCount <= 1)
        {
            return;
        }

        LeaveRenderingForTransfers();
        Texture.FillMipmaps(this, CurrentCommandBuffer, texture, range.LevelCount, Math.Max(1u, range.LayerCount));
    }

    private void LeaveRenderingForTransfers()
    {
        if (!_renderingOpen)
        {
            return;
        }

        SuspendRendering();
        _resumePending = true;
    }

    private void OpenPendingRendering()
    {
        if (_resumePending && !_hashing)
        {
            ResumeRendering();
        }
    }

    private SuspendedDrawing SuspendForDrawingInto(IRenderTarget color)
    {
        if (_drawingIntoDepth == _drawingInto.Count)
        {
            _drawingInto.Add(new SuspendedDrawing());
        }

        var drawing = _drawingInto[_drawingIntoDepth++];
        drawing.Targets = renderTargets;
        drawing.Depth = depthBuffer;
        drawing.Clear = ClearColor;
        drawing.Samples = MSAALevel;
        drawing.Origin = TargetOrigin;
        drawing.SaveClip(CurrentViewports, CurrentScissors);
        drawing.PassWasOpen = _renderingOpen || _resumePending;
        drawing.LevelTexture = _levelTexture;
        drawing.Level = _level;
        drawing.Own[0] = color;
        _levelTexture = null;
        SuspendRendering();
        return drawing;
    }

    private void LetGoOfDrawingInto()
    {
        while (_drawingIntoDepth > 1)
        {
            _drawingInto[--_drawingIntoDepth].LetGo();
        }

        if (_drawingIntoDepth == 1)
        {
            _drawingIntoDepth = 0;
            GiveBack(_drawingInto[0]);
        }

        _levelTexture = null;
    }

    private void BeginLevelRendering(ImageView view, AttachmentLoadOp load)
    {
        var attachment = new RenderingAttachmentInfo
        {
            ImageView = view,
            ImageLayout = ImageLayout.ColorAttachmentOptimal,
            LoadOp = load,
            StoreOp = AttachmentStoreOp.Store
        };
        BeginRendering(CurrentCommandBuffer, [attachment], null, Math.Max(1u, _levelTexture.Width >> (int)_level),
            Math.Max(1u, _levelTexture.Height >> (int)_level), Math.Max(1u, _levelTexture.Info.SubresourceRange.LayerCount));
    }

    private void DrawOverWhole(uint width, uint height)
    {
        TargetOrigin = default;
        SetViewports(new Viewport<float>(0, 0, width, height, 0, 1));
        SetScissors(new Rectangle<int>(0, 0, (int)width, (int)height));
    }

    private static void RecordBlit(CommandBuffer commands, ITexture source, Rectangle<int> from, ITexture target,
        Rectangle<int> into, Filter filter)
    {
        var blit = new ImageBlit
        {
            SrcSubresource = new ImageSubresourceLayers { AspectMask = ImageAspectFlagBits.ColorBit, LayerCount = 1 },
            DstSubresource = new ImageSubresourceLayers { AspectMask = ImageAspectFlagBits.ColorBit, LayerCount = 1 },
            SrcOffsets = new[]
            {
                new Offset3D { X = from.X, Y = from.Y, Z = 0 },
                new Offset3D { X = from.X + from.Width, Y = from.Y + from.Height, Z = 1 }
            },
            DstOffsets = new[]
            {
                new Offset3D { X = into.X, Y = into.Y, Z = 0 },
                new Offset3D { X = into.X + into.Width, Y = into.Y + into.Height, Z = 1 }
            }
        };
        commands.BlitImage(source.GetImage(), ImageLayout.TransferSrcOptimal, target.GetImage(),
            ImageLayout.TransferDstOptimal, 1, blit, filter);
    }
}
