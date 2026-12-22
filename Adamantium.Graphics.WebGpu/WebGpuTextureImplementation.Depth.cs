using System;
using System.Collections.Generic;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuTextureImplementation
{
    private const int CrowdedCount = 8;
    private const ulong ForgottenFrames = 120;

    private Dictionary<(uint Width, uint Height), DepthPart> _parts;
    private GpuTexture _drawnDepth;

    /// <summary>The view of its depth for targets of this size: a smaller one than its own has another image.</summary>
    public GpuTextureView DepthFor(uint width, uint height, bool isLoaded, ulong frame)
    {
        var (image, view) = width == Description.Width && height == Description.Height
            ? (Image, View)
            : PartOf(width, height, frame);
        if (isLoaded && _drawnDepth != null && !ReferenceEquals(_drawnDepth, image))
        {
            throw new NotSupportedException(
                $"WebGPU goes on with a depth buffer only at the size it was drawn at, not {width}x{height}.");
        }

        _drawnDepth = image;
        return view;
    }

    /// <summary>The image its depth was last drawn into, which is of this size.</summary>
    public GpuTexture DepthDrawn(uint width, uint height)
    {
        if (_drawnDepth != null && !ReferenceEquals(_drawnDepth, Image))
        {
            throw new NotSupportedException($"The depth was last drawn smaller than {width}x{height}.");
        }

        return Image;
    }

    private (GpuTexture Image, GpuTextureView View) PartOf(uint width, uint height, ulong frame)
    {
        _parts ??= [];
        if (_parts.TryGetValue((width, height), out var part))
        {
            part.Frame = frame;
            return (part.Image, part.View);
        }

        if (_parts.Count >= CrowdedCount)
        {
            ForgetParts(frame);
        }

        var image = _main.Device.CreateTexture(new GpuTextureDescriptor
        {
            Label = _texture.Name ?? "", Size = new GpuExtent3D(width, height),
            SampleCount = (uint)Description.Samples,
            Format = Description.Format.WebGpuFormat(_main.GraphicsAdapter), Usage = GpuTextureUsage.RenderAttachment
        });
        _parts.Add((width, height), new DepthPart(image, image.CreateView()) { Frame = frame });
        return (image, _parts[(width, height)].View);
    }

    private void ForgetParts(ulong frame)
    {
        List<(uint, uint)> unused = [];
        foreach (var (size, part) in _parts)
        {
            if (part.Frame + ForgottenFrames < frame)
            {
                unused.Add(size);
            }
        }

        foreach (var size in unused)
        {
            _parts.Remove(size, out var part);
            part.Dispose();
        }
    }

    private void DisposeParts()
    {
        if (_parts != null)
        {
            foreach (var part in _parts.Values)
            {
                part.Dispose();
            }
        }

        _parts = null;
        _drawnDepth = null;
    }

    private sealed class DepthPart(GpuTexture image, GpuTextureView view) : IDisposable
    {
        public GpuTexture Image { get; } = image;

        public GpuTextureView View { get; } = view;

        public ulong Frame { get; set; }

        public void Dispose()
        {
            View.Dispose();
            Image.Destroy();
            Image.Dispose();
        }
    }
}
