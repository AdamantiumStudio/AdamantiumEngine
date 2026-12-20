using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics;

// A rendering begun from a description in the middle of the frame, and copies between textures: the barriers and the
// rendering set aside and taken up again as it was are the device's; the targets, how they begin, the target origin
// and the new rendering's viewports and scissors are the caller's. A rendering left for a copy opens again only as the
// next draw needs it. Nothing here allocates once the frames have warmed up.
internal partial class VulkanGraphicsDevice
{
    private readonly List<SetAsideRendering> _setAside = [];
    private readonly ReusableBarrier _barrier = new();
    private readonly ReusableRenderingInfo _renderingInfo = new();
    private readonly ReusableBlit _blit = new();
    private int _setAsideDepth;
    private bool _renderingOpen;
    private bool _resumePending;
    private ITexture _levelTexture;
    private uint _level;

    public void BeginRendering(in RenderingDescription description)
    {
        RefuseWhileIssuingAside(nameof(BeginRendering));
        var texture = description.Texture;
        var colors = description.Colors;
        if (texture == null && colors.IsEmpty)
        {
            throw new ArgumentException("A rendering draws into color targets or into a level of a texture.",
                nameof(description));
        }

        if (texture != null && (!colors.IsEmpty || description.Depth != null))
        {
            throw new ArgumentException("A rendering into a level of a texture takes no color targets and no depth.",
                nameof(description));
        }

        if (texture == null && description.Level != 0)
        {
            throw new ArgumentException("A level is drawn into only with the texture it is a level of.", nameof(description));
        }

        foreach (var color in colors)
        {
            if (color == null)
            {
                throw new ArgumentException("A rendering's color targets are none of them null.", nameof(description));
            }

            if (color.Width < colors[0].Width || color.Height < colors[0].Height || color.MSAALevel != colors[0].MSAALevel)
            {
                throw new ArgumentException(
                    "A rendering's color targets have the first one's count of samples and are no smaller than it.",
                    nameof(description));
            }
        }

        if (description.Depth is { } depth && !colors.IsEmpty
            && (depth.Width < colors[0].Width || depth.Height < colors[0].Height))
        {
            throw new ArgumentException("A rendering's depth buffer is no smaller than its first color target.",
                nameof(description));
        }

        ImageView levelView = null;
        if (texture != null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(description.Level,
                Math.Max(1u, texture.Info.SubresourceRange.LevelCount));
            levelView = texture.GetLevelView(description.Level);
        }

        var setAside = SetAside();
        try
        {
            if (texture != null)
            {
                OpenLevel(texture, description.Level, levelView, description.ColorLoad, description.ClearColor);
            }
            else
            {
                OpenTargets(setAside.HoldColors(colors), description.ColorLoad, description.ClearColor, description.Depth,
                    description.DepthLoad, description.ClearDepth, description.ClearStencil);
            }

            TargetOrigin = description.TargetOrigin;
        }
        catch
        {
            SuspendRendering();
            _setAsideDepth--;
            GiveBack(setAside);
            throw;
        }
    }

    public void EndRendering()
    {
        RefuseWhileIssuingAside(nameof(EndRendering));
        if (_setAsideDepth == 0)
        {
            throw new InvalidOperationException("No rendering begun from a description is open.");
        }

        var setAside = _setAside[--_setAsideDepth];
        SuspendRendering();
        if (_levelTexture != null)
        {
            RecordImageMemoryBarrier(CurrentCommandBuffer, _levelTexture, AccessFlagBits2.ColorAttachmentWriteBit,
                AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
                PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit, _level, 1);
        }
        else
        {
            foreach (var color in setAside.Colors)
            {
                TransitionToShaderRead(color);
            }
        }

        GiveBack(setAside);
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
        _blit.Record(commands, source.GetImage(), 0, from, 1, target.GetImage(), 0, into, 1, 1, (Filter)filter);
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
        _blit.Record(commands, source.GetImage(), 0, new Rectangle<int>(0, 0, (int)source.Width, (int)source.Height), 1,
            target.GetImage(), 0, new Rectangle<int>(0, 0, (int)target.Width, (int)target.Height), 1, 1, Filter.Linear);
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
        Texture.FillMipmaps(this, CurrentCommandBuffer, texture, range.LevelCount, Math.Max(1u, range.LayerCount), _blit);
    }

    private void OpenTargets(IRenderTarget[] colors, LoadAction colorLoad, Color clearColor, IDepthStencilBuffer depth,
        LoadAction depthLoad, float clearDepth, uint clearStencil)
    {
        var commands = CurrentCommandBuffer;
        foreach (var color in colors)
        {
            if (colorLoad != LoadAction.Load)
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
                    AccessFlagBits2.ColorAttachmentWriteBit, ImageLayout.ShaderReadOnlyOptimal,
                    ImageLayout.ColorAttachmentOptimal, PipelineStageFlagBits2.FragmentShaderBit,
                    PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
            }
            else
            {
                RecordImageMemoryBarrier(commands, color, AccessFlagBits2.ShaderReadBit,
                    AccessFlagBits2.ColorAttachmentReadBit | AccessFlagBits2.ColorAttachmentWriteBit,
                    ImageLayout.ShaderReadOnlyOptimal, ImageLayout.ColorAttachmentOptimal,
                    PipelineStageFlagBits2.FragmentShaderBit, PipelineStageFlagBits2.ColorAttachmentOutputBit, 0, ~0U);
            }
        }

        if (depth != null)
        {
            const PipelineStageFlagBits2 depthTests =
                PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit;
            RecordImageMemoryBarrier(commands, depth, AccessFlagBits2.DepthStencilAttachmentWriteBit,
                AccessFlagBits2.DepthStencilAttachmentReadBit | AccessFlagBits2.DepthStencilAttachmentWriteBit,
                depthLoad == LoadAction.Load ? ImageLayout.DepthStencilAttachmentOptimal : ImageLayout.Undefined,
                ImageLayout.DepthStencilAttachmentOptimal, depthTests, depthTests, 0, ~0U);
        }

        SetRenderTargets(colors);
        SetDepthBuffer(depth);
        MSAALevel = colors[0].MSAALevel;
        OpenRendering(commands, (AttachmentLoadOp)colorLoad, clearColor, (AttachmentLoadOp)depthLoad, clearDepth,
            clearStencil);
    }

    private void OpenLevel(ITexture texture, uint level, ImageView view, LoadAction load, Color clearColor)
    {
        var loads = load == LoadAction.Load;
        RecordImageMemoryBarrier(CurrentCommandBuffer, texture, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.ColorAttachmentWriteBit | (loads ? AccessFlagBits2.ColorAttachmentReadBit : AccessFlagBits2.None),
            loads ? ImageLayout.ShaderReadOnlyOptimal : ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
            PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, level, 1);
        _levelTexture = texture;
        _level = level;
        SetDepthBuffer(null);
        MSAALevel = MSAALevel.None;
        BeginLevelRendering(view, (AttachmentLoadOp)load, clearColor);
    }

    private void BeginLevelRendering(ImageView view, AttachmentLoadOp load, Color clearColor)
    {
        _renderingInfo.SetClear(clearColor, 0, 0);
        var attachment = _renderingInfo.Color(0);
        attachment.ImageView = view;
        attachment.ImageLayout = ImageLayout.ColorAttachmentOptimal;
        attachment.LoadOp = load;
        attachment.StoreOp = AttachmentStoreOp.Store;
        BeginRendering(CurrentCommandBuffer, 1, false, Math.Max(1u, _levelTexture.Width >> (int)_level),
            Math.Max(1u, _levelTexture.Height >> (int)_level), Math.Max(1u, _levelTexture.Info.SubresourceRange.LayerCount));
    }

    private SetAsideRendering SetAside()
    {
        if (_setAsideDepth == _setAside.Count)
        {
            _setAside.Add(new SetAsideRendering());
        }

        var setAside = _setAside[_setAsideDepth++];
        setAside.Targets = renderTargets;
        setAside.Depth = depthBuffer;
        setAside.Samples = MSAALevel;
        setAside.PassWasOpen = _renderingOpen || _resumePending;
        setAside.LevelTexture = _levelTexture;
        setAside.Level = _level;
        setAside.Origin = TargetOrigin;
        setAside.SaveClip(CurrentViewports, CurrentScissors);
        _levelTexture = null;
        SuspendRendering();
        return setAside;
    }

    private void GiveBack(SetAsideRendering setAside)
    {
        SetRenderTargets(setAside.Targets ?? []);
        SetDepthBuffer(setAside.Depth);
        MSAALevel = setAside.Samples;
        TargetOrigin = setAside.Origin;
        if (setAside.Viewports.Length == 0)
        {
            viewportsArray = [];
        }
        else
        {
            SetViewports(setAside.Viewports);
        }

        if (setAside.Scissors.Length == 0)
        {
            scissorsArray = [];
        }
        else
        {
            SetScissors(setAside.Scissors);
        }

        _levelTexture = setAside.LevelTexture;
        _level = setAside.Level;
        _resumePending = setAside.PassWasOpen;
        setAside.LetGo();
    }

    private void LetGoOfSetAside()
    {
        while (_setAsideDepth > 1)
        {
            _setAside[--_setAsideDepth].LetGo();
        }

        if (_setAsideDepth == 1)
        {
            _setAsideDepth = 0;
            GiveBack(_setAside[0]);
        }

        _levelTexture = null;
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
}
