using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

internal sealed partial class MetalGraphicsDevice
{
    private readonly MetalArguments _blitArguments;

    public void UploadFrameTexture(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions)
    {
        CheckRegions(texture, regions);
        var copies = OpenTransfers();
        foreach (var region in regions)
        {
            var (page, offset) = Pages.Allocate((ulong)region.Pixels.Length,
                MetalTextureImplementation.TexelAlignment);
            page.SetData(region.Pixels.Span, (uint)offset);
            texture.Metal.Write(copies, region, page.Metal.Memory.Handle, offset);
        }

        texture.Layout = TextureLayout.ShaderRead;
    }

    public void CopyRegion(ITexture source, Rectangle<int> from, ITexture target, Rectangle<int> into,
        TextureFilter filter)
    {
        // One of negative height is taken upside down: it reaches up from its Y.
        CheckInside(source, from.Height < 0
            ? new Rectangle<int>(from.X, from.Y + from.Height, from.Width, -from.Height)
            : from);
        CheckInside(target, into);

        // A window's image is drawn into alone.
        var isCopied = from.Width == into.Width && from.Height == into.Height &&
                       source.SurfaceFormat == target.SurfaceFormat && !ReferenceEquals(source, target) &&
                       !target.Metal.Image.IsFramebufferOnly && source.Metal.Chroma == null;
        if (isCopied)
        {
            OpenTransfers().CopyFromTexture(source.Metal.Image, 0, 0, GetOrigin(from),
                new MetalSize { Width = (ulong)from.Width, Height = (ulong)from.Height, Depth = 1 }, target.Metal.Image, 0, 0,
                GetOrigin(into));
        }
        else
        {
            DrawScaled(source, from, target, into, filter);
        }

        target.Layout = TextureLayout.ShaderRead;
    }

    public void BlitImage(ITexture source, ITexture target) =>
        DrawScaled(source, GetWhole(source), target, GetWhole(target), TextureFilter.Linear);

    public void FillMipmaps(ITexture texture)
    {
        if (texture.Description.MipLevels <= 1)
        {
            return;
        }

        LeaveRenderingForTransfers();
        texture.Metal.FillMipmaps(Commands);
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

        SetScissor(clipped);
        SetRaster(MetalRasterState.Initial);
        SetDepth(MetalDepthClear.Writing);
        MainDevice.DepthClear.Draw(_pass, _targetLayout, clipped, depth);
        _drawnShaders = null;
        _drawnViewport = null;
    }

    public void CopyIntoLayer(ITexture source, ITexture target, uint layer)
    {
        CheckOnePlane(source);
        CheckOnePlane(target);
        OpenTransfers().CopyFromTexture(source.Metal.Image, 0, 0, default,
            new MetalSize { Width = source.Width, Height = source.Height, Depth = 1 }, target.Metal.Image, layer, 0,
            default);
        target.Layout = TextureLayout.ShaderRead;
    }

    public void CopyIntoTexture(IBuffer source, ITexture target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if ((source.Usage & BufferUsageFlags.TransferSrc) == 0)
        {
            throw new ArgumentException("The buffer is not made to be copied from (TransferSrc)", nameof(source));
        }

        CheckOnePlane(target);
        var needed = (ulong)target.SurfaceFormat.SizeInBytesOf(target.Width, target.Height) *
                     Math.Max(1u, target.Depth);
        if (source.TotalSize < needed)
        {
            throw new ArgumentException($"The buffer holds {source.TotalSize} bytes; the texture's level takes {needed}",
                nameof(source));
        }

        target.Metal.Fill(OpenTransfers(), source.Metal.Memory.Handle);
        if (target.Description.MipLevels > 1)
        {
            target.Metal.FillMipmaps(Commands);
        }

        target.Layout = TextureLayout.ShaderRead;
    }

    public void CopyIntoBuffer(ITexture source, IBuffer target, uint width, uint height)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if (source.MSAALevel != MSAALevel.None)
        {
            throw new ArgumentException("A texture of many samples is resolved before it is copied.", nameof(source));
        }

        if ((target.Usage & BufferUsageFlags.TransferDst) == 0)
        {
            throw new ArgumentException("The buffer is not made to be copied into (TransferDst)", nameof(target));
        }

        CheckOnePlane(source);
        var needed = (ulong)source.SurfaceFormat.SizeInBytesOf(width, height);
        if (target.TotalSize < needed)
        {
            throw new ArgumentException($"The buffer holds {target.TotalSize} bytes; the picture takes {needed}",
                nameof(target));
        }

        var size = new MetalSize
        {
            Width = Math.Min(source.Width, width), Height = Math.Min(source.Height, height), Depth = 1
        };
        OpenTransfers().CopyFromTexture(source.Metal.Image, 0, 0, default, size, target.Metal.Memory.Handle, 0,
            (ulong)source.SurfaceFormat.SizeInBytesOf(width, 1), needed);
    }

    public void ResolveDepthInto(IDepthStencilBuffer into)
    {
        if (_depth == null)
        {
            throw new InvalidOperationException("No depth buffer is drawn into to resolve.");
        }

        ArgumentNullException.ThrowIfNull(into);
        if (into.MSAALevel != MSAALevel.None || into.Width != _depth.Width || into.Height != _depth.Height ||
            into.SurfaceFormat != _depth.SurfaceFormat)
        {
            throw new ArgumentException("Depth is resolved into one sample of the depth buffer's format and size.",
                nameof(into));
        }

        if (_depth.MSAALevel == MSAALevel.None)
        {
            return;
        }

        _depthResolvedFrom = _depth;
        _depthResolvedInto = into;
        _isDepthResolved = false;
    }

    public void CopyDepthBuffer(IDepthStencilBuffer into)
    {
        if (_depth == null)
        {
            throw new InvalidOperationException("No depth buffer is drawn into to copy.");
        }

        if (_depth.MSAALevel == MSAALevel.None)
        {
            OpenTransfers().CopyFromTexture(_depth.Metal.Image, 0, 0, default,
                new MetalSize { Width = _depth.Width, Height = _depth.Height, Depth = 1 }, into.Metal.Image, 0, 0,
                default);
        }
        else if (_isDepthResolved && ReferenceEquals(_depthResolvedInto, into) &&
                 ReferenceEquals(_depthResolvedFrom, _depth))
        {
            // Resolved as the rendering suspended for this ended; done resolving, so those reading it write none.
            StopResolvingDepth();
        }
        else
        {
            throw new InvalidOperationException(
                "A depth buffer of many samples is resolved as its rendering ends: ResolveDepthInto before it begins.");
        }

        into.Layout = TextureLayout.ShaderRead;
    }

    private static Origin GetOrigin(Rectangle<int> area) => new() { X = (ulong)area.X, Y = (ulong)area.Y };

    private static Rectangle<int> GetWhole(ITexture texture) => new(0, 0, (int)texture.Width, (int)texture.Height);

    /// <summary>Refuses a part that reaches past a texture: Metal ends the process over one.</summary>
    private static void CheckInside(ITexture texture, Rectangle<int> area)
    {
        if (area.X < 0 || area.Y < 0 || area.Width <= 0 || area.Height <= 0 ||
            (long)area.X + area.Width > texture.Width || (long)area.Y + area.Height > texture.Height)
        {
            throw new ArgumentException($"{area} is not inside {texture.Name} of {texture.Width}x{texture.Height}.",
                nameof(area));
        }
    }

    private static void CheckOnePlane(ITexture texture)
    {
        if (texture.Metal.Chroma != null)
        {
            throw new NotSupportedException($"{texture.Name} of {texture.SurfaceFormat} is written in regions and drawn by " +
                                            "an effect that samples it as RGB, not copied in a frame.");
        }
    }

    private void DrawScaled(ITexture source, Rectangle<int> from, ITexture target, Rectangle<int> into,
        TextureFilter filter)
    {
        CheckOnePlane(source);
        if (!target.Metal.Image.Usage.HasFlag(MetalTextureUsage.RenderTarget))
        {
            throw new NotSupportedException($"Metal scales by drawing, and {target.Name} of {target.SurfaceFormat} " +
                                            "is not made to be drawn into.");
        }

        LeaveRenderingForTransfers();
        MainDevice.Blit.Draw(Commands, _nextPass, _blitArguments, Pages, source, from, target, into, filter);
    }
}
