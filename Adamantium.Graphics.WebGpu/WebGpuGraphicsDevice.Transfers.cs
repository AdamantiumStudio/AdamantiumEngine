using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuGraphicsDevice
{
    public void CopyRegion(ITexture source, Rectangle<int> from, ITexture target, Rectangle<int> into,
        TextureFilter filter)
    {
        LeaveRenderingForTransfers();
        var isCopied = from.Width == into.Width && from.Height == into.Height &&
                       source.SurfaceFormat == target.SurfaceFormat && !ReferenceEquals(source, target);
        if (isCopied)
        {
            FrameEncoder().CopyTextureToTexture(
                new GpuTexelCopyTextureInfo { Texture = source.WebGpu.Image, Origin = OriginOf(from) },
                new GpuTexelCopyTextureInfo { Texture = target.WebGpu.Image, Origin = OriginOf(into) },
                new GpuExtent3D((uint)from.Width, (uint)from.Height));
        }
        else
        {
            MainDevice.Blit.Draw(FrameEncoder(), ConstantPages, source, from, target, into, filter);
        }

        target.Layout = TextureLayout.ShaderRead;
    }

    public void BlitImage(ITexture source, ITexture target)
    {
        LeaveRenderingForTransfers();
        MainDevice.Blit.Draw(FrameEncoder(), ConstantPages, source, WholeOf(source), target, WholeOf(target),
            TextureFilter.Linear);
    }

    public void FillMipmaps(ITexture texture)
    {
        if (texture.Description.MipLevels <= 1)
        {
            return;
        }

        LeaveRenderingForTransfers();
        texture.WebGpu.FillMipmaps(FrameEncoder());
    }

    public void ClearDepthInRect(Rectangle<int> area, float depth = 0f)
    {
        if (_depth == null || area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        OpenPendingRendering();
        var clipped = ClipToPass(area);
        if (_pass == null || clipped.Width == 0 || clipped.Height == 0)
        {
            return;
        }

        MainDevice.DepthClear.Draw(_pass, _targetLayout, clipped, depth);
        ForgetPassState();
    }

    public void CopyIntoLayer(ITexture source, ITexture target, uint layer)
    {
        FrameEncoder().CopyTextureToTexture(new GpuTexelCopyTextureInfo { Texture = source.WebGpu.Image },
            new GpuTexelCopyTextureInfo { Texture = target.WebGpu.Image, Origin = new GpuOrigin3D(0, 0, layer) },
            new GpuExtent3D(source.Width, source.Height));
        target.Layout = TextureLayout.ShaderRead;
    }

    public void CopyDepthBuffer(IDepthStencilBuffer into)
    {
        if (_depth == null)
        {
            return;
        }

        if (_depth.MSAALevel != MSAALevel.None)
        {
            throw new NotSupportedException("The WebGPU back end copies a depth buffer of one sample alone.");
        }

        FrameEncoder().CopyTextureToTexture(
            new GpuTexelCopyTextureInfo { Texture = _depth.WebGpu.DepthDrawn(_depth.Width, _depth.Height) },
            new GpuTexelCopyTextureInfo { Texture = into.WebGpu.Image }, new GpuExtent3D(_depth.Width, _depth.Height));
        into.Layout = TextureLayout.ShaderRead;
    }

    /// <summary>Nothing for one sample, which is copied; many are refused as they are copied.</summary>
    public void ResolveDepthInto(IDepthStencilBuffer into)
    {
    }

    private static GpuOrigin3D OriginOf(Rectangle<int> area) => new((uint)area.X, (uint)area.Y);

    private static Rectangle<int> WholeOf(ITexture texture) => new(0, 0, (int)texture.Width, (int)texture.Height);
}
