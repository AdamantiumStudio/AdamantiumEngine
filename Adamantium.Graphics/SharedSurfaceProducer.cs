using System;
using System.Diagnostics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics;

/// <summary>An <see cref="ISharedSurfaceProducer"/> through a ring of <see cref="SharedSurface"/>s: each frame is copied
/// into the surface the consumer gave back last; a new size or way of sharing gets a new ring, handed to the consumer
/// once it holds its first frame - the old one retired after it, as its submits may still use its semaphores.</summary>
public sealed class SharedSurfaceProducer : ISharedSurfaceProducer
{
    private readonly ISharedSurfaceConsumer _consumer;
    private readonly SurfaceFormat _format;
    private readonly uint _bufferCount;
    private SharedSurface _surface;
    private SharedSurface _pendingSurface;
    private ulong _lastProduced;
    private ulong[] _written = [];
    private ulong _demandSeen;
    private Action _askFrame;
    private SharedSurfaceDescriptor _unannouncedDescriptor;
    private ulong _unannouncedFrame;
    private ulong _lastSubmitted;

    /// <summary>A producer for <paramref name="consumer"/>, in <paramref name="format"/>, rotating through
    /// <paramref name="bufferCount"/> surfaces: with three, the frame drawn on the consumer's ask goes to the surface of
    /// two frames back, not to the one the consumer is still copying.</summary>
    public SharedSurfaceProducer(ISharedSurfaceConsumer consumer, SurfaceFormat format, uint bufferCount = 3)
    {
        _consumer = consumer ?? throw new ArgumentNullException(nameof(consumer));
        if (format.PlaneCount > 1)
        {
            throw new NotSupportedException($"Frames of {format} are not drawn; they are written plane by plane.");
        }

        _format = format;
        _bufferCount = bufferCount;
    }

    internal SharedSurface Surface => _surface;

    public bool HandsOverWithNextFrame => _pendingSurface != null;

    public void Produce(IGraphicsDevice device, ITexture frame, uint width, uint height, bool inDevice)
    {
        HandOverPendingSurface();
        if (StartSurfaceForNewSize(device, frame, width, height, inDevice))
        {
            _consumer.AskFrame();
            return;
        }

        if (_surface == null || _pendingSurface != null)
        {
            return;
        }

        var index = FreeSurface();
        if (index < 0)
        {
            return;
        }

        _surface.SurfaceAt(index).CopyInFrame(device, frame, _written[index], _lastProduced + 1);
        _lastProduced++;
        _written[index] = _lastProduced;
        _unannouncedDescriptor = _surface.Descriptor;
        _unannouncedFrame = _lastProduced;
    }

    public void NoteSubmitted()
    {
        if (_unannouncedDescriptor == null)
        {
            return;
        }

        _unannouncedDescriptor.NoteSubmitted(_unannouncedFrame);
        _unannouncedDescriptor = null;
        _lastSubmitted = _unannouncedFrame;
        _consumer.NoteFrameSubmitted();
    }

    public bool WaitUntilShown(TimeSpan timeout)
    {
        if (_surface == null || _pendingSurface != null)
        {
            return true;
        }

        var start = Stopwatch.GetTimestamp();
        _demandSeen = _surface.Descriptor.Demand.WaitBeyond(_demandSeen, timeout);
        // One frame is drawn on the card while the next is prepared: more queued on a busy card come out in bunches,
        // some never shown. A surface written since has been given back, so its frame is done.
        var before = _lastSubmitted - 1;
        var index = Array.IndexOf(_written, before);
        if (index >= 0)
        {
            _surface.SurfaceAt(index).WaitProduced(before, Left(timeout, start));
        }

        var oldest = OldestSurface();
        var shown = _surface.SurfaceAt(oldest).WaitConsumed(_written[oldest], Left(timeout, start));
        if (!shown)
        {
            _surface.Descriptor.Demand.WhenBeyond(_demandSeen, _askFrame ??= _consumer.AskFrame);
        }

        return shown;
    }

    public void Release(bool retire)
    {
        if (_surface != null)
        {
            _consumer.Unbind(_surface.Descriptor);
        }

        if (retire)
        {
            Retire(_surface);
            Retire(_pendingSurface);
        }
        else
        {
            _surface?.Dispose();
            _pendingSurface?.Dispose();
        }

        _surface = null;
        _pendingSurface = null;
    }

    public void Dispose() => Release(retire: true);

    private static TimeSpan Left(TimeSpan timeout, long start)
    {
        var left = timeout - Stopwatch.GetElapsedTime(start);
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    private int FreeSurface()
    {
        var oldest = OldestSurface();
        return _surface.SurfaceAt(oldest).ConsumeValue >= _written[oldest] ? oldest : -1;
    }

    private int OldestSurface()
    {
        var oldest = 0;
        for (var i = 1; i < _written.Length; i++)
        {
            if (_written[i] < _written[oldest])
            {
                oldest = i;
            }
        }

        return oldest;
    }

    private bool StartSurfaceForNewSize(IGraphicsDevice device, ITexture frame, uint width, uint height, bool inDevice)
    {
        if (_pendingSurface != null)
        {
            return true;
        }

        if (width == 0 || height == 0)
        {
            return false;
        }

        if (_surface != null && _surface.Width == width && _surface.Height == height
            && (_surface.Descriptor.DeviceSurface != null) == inDevice)
        {
            return false;
        }

        _pendingSurface = inDevice
            ? SharedSurface.CreateInDevice(device, width, height, _format, bufferCount: _bufferCount)
            : SharedSurface.CreateExportable(device, width, height, _format, bufferCount: _bufferCount);
        _pendingSurface.CopyInFrame(device, frame, 0, 1);
        _unannouncedDescriptor = _pendingSurface.Descriptor;
        _unannouncedFrame = 1;
        return true;
    }

    private void HandOverPendingSurface()
    {
        if (_pendingSurface == null || _pendingSurface.ProduceValue == 0)
        {
            return;
        }

        var replaced = _surface;
        _surface = _pendingSurface;
        _pendingSurface = null;
        _lastProduced = 1;
        _lastSubmitted = 1;
        _written = new ulong[_surface.BufferCount];
        _written[0] = 1;
        _demandSeen = 0;
        _consumer.Bind(_surface.Descriptor);
        Retire(replaced);
    }

    private static void Retire(SharedSurface surface)
    {
        surface?.GraphicsDevice.AddToDeferDisposeQueue(surface);
    }
}
