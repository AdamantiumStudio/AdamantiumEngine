using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Metal;

/// <summary>Metal's side of a surface shared within a main device: its image, and the timelines of the frames written
/// and given back. All work is on the one queue, so nothing on the card waits for them.</summary>
internal sealed class MetalSharedSurfaceImplementation : ISharedSurfaceImplementation
{
    private readonly MetalMainGraphicsDevice _main;
    private readonly MetalSharedSurfaceImplementation _producer;
    private readonly TimelineSemaphore _produced;
    private readonly TimelineSemaphore _consumed;
    private ITexture _surface;
    private ulong _lastWritten;

    public MetalSharedSurfaceImplementation(MetalMainGraphicsDevice main)
    {
        _main = main;
        // Of the device that lasts as long as the main one: a consumer reads them after the producer's device is gone.
        _produced = new TimelineSemaphore(main.ResourceLoaderDevice, "SharedSurface(produced)");
        _consumed = new TimelineSemaphore(main.ResourceLoaderDevice, "SharedSurface(consumed)");
    }

    private MetalSharedSurfaceImplementation(MetalSharedSurfaceImplementation producer)
    {
        _main = producer._main;
        _producer = producer;
        _produced = producer._produced;
        _consumed = producer._consumed;
    }

    public ulong ProduceValue => _produced.Value;

    public ulong ConsumeValue => _consumed.Value;

    public bool TakesHostFrames => false;

    public ITextureImplementation CreateImage(ITexture surface)
    {
        _surface = surface;
        if (_producer != null)
        {
            return _producer._surface.Metal.CreateView(surface);
        }

        var image = new MetalTextureImplementation(_main, surface);
        image.Create();
        return image;
    }

    /// <summary>Nothing to do: it is whole once its image is made, and has no handles.</summary>
    public void Open(SharedSurfaceDescriptor descriptor)
    {
    }

    public ISharedSurfaceImplementation Take(IGraphicsDevice device)
    {
        CheckSameMainDevice(device);
        return new MetalSharedSurfaceImplementation(this);
    }

    public bool WaitConsumed(ulong value, TimeSpan timeout) =>
        value <= ConsumeValue ||
        _consumed.Metal.Event.WaitUntilSignaledValue(value, (ulong)Math.Ceiling(timeout.TotalMilliseconds));

    public bool WaitProduced(ulong value, TimeSpan timeout) =>
        value <= ProduceValue ||
        _produced.Metal.Event.WaitUntilSignaledValue(value, (ulong)Math.Ceiling(timeout.TotalMilliseconds));

    public ulong CopyNewestHostFrame(IGraphicsDevice device) => 0;

    public void CopyFrameAndRelease(IGraphicsDevice device, ulong frame, ITexture copy,
        IReadOnlyList<ISharedSurfaceImplementation> ring)
    {
        _surface.Metal.CopyLayersTo(copy, 1, TextureLayout.ShaderRead);
        foreach (var surface in ring)
        {
            ((MetalSharedSurfaceImplementation)surface).GiveBack(frame);
        }
    }

    public void CopyInFrame(IGraphicsDevice device, ITexture frame, ulong givenBack, ulong value)
    {
        CheckSameMainDevice(device);
        // While a panel is resized, the two differ in size for a frame.
        var copied = new Rectangle<int>(0, 0, (int)Math.Min(frame.Width, _surface.Width),
            (int)Math.Min(frame.Height, _surface.Height));
        device.CopyRegion(frame, copied, _surface, copied, TextureFilter.Nearest);
        device.SignalTimeline(_produced, value);
    }

    public bool Write(IGraphicsDevice device, IReadOnlyList<TextureRegionUpdate> regions, ulong frame)
    {
        CheckWritable(device, frame);
        if (regions.Count == 0)
        {
            return false;
        }

        foreach (var region in regions)
        {
            region.CheckFits(_surface, inPlanes: true);
        }

        _surface.Metal.Write(regions);
        NoteWritten(frame);
        return true;
    }

    public bool CopyFrom(IGraphicsDevice device, IntPtr handle, SharedHandleType handleType, uint width, uint height,
        IReadOnlyList<Rectangle<int>> regions, ulong frame)
    {
        CheckWritable(device, frame);
        if (handleType != SharedHandleType.IOSurface)
        {
            throw new NotSupportedException($"The Metal back end copies from an IOSurface, not from a {handleType}.");
        }

        using var picture = new MetalImportedPicture(_main, handle, _surface.SurfaceFormat);
        var copied = ClipToBoth(regions, (int)Math.Min(width, picture.Width), (int)Math.Min(height, picture.Height));
        if (copied.Count == 0)
        {
            return false;
        }

        _surface.Metal.CopyFrom(picture, copied);
        _main.Queue.Wait(NoteWritten(frame));
        return true;
    }

    public bool CopyFrom(IGraphicsDevice device, ReadOnlySpan<DmaBufPlane> planes, ulong modifier, uint width,
        uint height, IReadOnlyList<Rectangle<int>> regions, ulong frame) =>
        throw new NotSupportedException("The Metal back end copies from an IOSurface, not from a DMA-BUF of Linux.");

    /// <summary>Lets go of the timelines, unless they are the producer's.</summary>
    public void Dispose()
    {
        if (_producer == null)
        {
            _produced.Dispose();
            _consumed.Dispose();
        }
    }

    /// <summary>The parts of <paramref name="regions"/> inside both the surface and a picture of this size; of NV12 they
    /// are widened to whole texels of its color.</summary>
    private List<Rectangle<int>> ClipToBoth(IReadOnlyList<Rectangle<int>> regions, int width, int height)
    {
        var step = _surface.SurfaceFormat.PlaneCount > 1 ? 2 : 1;
        var right = Math.Min(width, (int)_surface.Width) / step * step;
        var bottom = Math.Min(height, (int)_surface.Height) / step * step;
        var clipped = new List<Rectangle<int>>(regions.Count);
        foreach (var region in regions)
        {
            var x = Math.Clamp(region.X, 0, right) / step * step;
            var y = Math.Clamp(region.Y, 0, bottom) / step * step;
            var endX = Math.Clamp((region.X + region.Width + step - 1) / step * step, x, right);
            var endY = Math.Clamp((region.Y + region.Height + step - 1) / step * step, y, bottom);
            if (region is { Width: > 0, Height: > 0 } && endX > x && endY > y)
            {
                clipped.Add(new Rectangle<int>(x, y, endX - x, endY - y));
            }
        }

        return clipped;
    }

    /// <summary>Has consumers told of <paramref name="frame"/> once what is committed is done; gives the number on the
    /// queue by which they are.</summary>
    private ulong NoteWritten(ulong frame)
    {
        _lastWritten = frame;
        return _main.Queue.Signal(_produced.Metal.Event, frame);
    }

    /// <summary>Gives back, once what is committed is done, the frame it holds if that is no newer than
    /// <paramref name="frame"/>.</summary>
    private void GiveBack(ulong frame)
    {
        var held = ProduceValue;
        if (held <= frame && held > ConsumeValue)
        {
            _main.Queue.Signal(_consumed.Metal.Event, held);
        }
    }

    private void CheckSameMainDevice(IGraphicsDevice device)
    {
        if (!ReferenceEquals(device.MainDevice, _main))
        {
            throw new NotSupportedException("The surface is shared within its main device, not with another.");
        }
    }

    private void CheckWritable(IGraphicsDevice device, ulong frame)
    {
        if (_producer != null)
        {
            throw new InvalidOperationException("A surface taken by a consumer is not written; its producer's is.");
        }

        CheckSameMainDevice(device);
        if (frame <= _lastWritten)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), $"Frame {frame} is not past {_lastWritten}, written before.");
        }

        if (ConsumeValue < _lastWritten)
        {
            throw new InvalidOperationException($"Frame {_lastWritten} written to this surface is not given back yet.");
        }
    }
}
