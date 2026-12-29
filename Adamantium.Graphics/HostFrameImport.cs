using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics;

/// <summary>One surface's side of a ring of frames in memory of the process: copies the newest frame of its size in on the
/// card, from the slot itself or, where the device does not take it, through a staging buffer.</summary>
internal sealed class HostFrameImport : IDisposable
{
    private readonly IMainGraphicsDevice _main;
    private readonly ImportedFrameRings _rings;
    private readonly ImportedFrameRing _ring;
    private readonly uint _width;
    private readonly uint _height;
    private readonly IBuffer _staging;
    // The device the last copy was submitted on, and the number it gave it.
    private IGraphicsDevice _copier;
    private ulong _copy;
    private ulong _latest;
    private int _copiedSlot = -1;
    private ulong _copiedFrame;
    private bool _disposed;

    public HostFrameImport(IGraphicsDevice device, ImportedFrameRings rings, SharedSurfaceDescriptor descriptor,
        bool importSlots = true)
    {
        _width = descriptor.Width;
        _height = descriptor.Height;
        _rings = rings;
        _main = device.MainDevice;
        _ring = rings.Hold(_main, descriptor);
        ImportsSlots = importSlots && _ring.Slots.Length > 0;
        try
        {
            if (!ImportsSlots)
            {
                _staging = Buffer.New(device, (ulong)_ring.Reader.Pixels(0, _width, _height).Length,
                    BufferUsageFlags.TransferSrc, BufferMemoryUsage.StreamFromCpuToGpu);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Whether the frames are copied from the slots themselves, not through a staging buffer.</summary>
    public bool ImportsSlots { get; }

    private bool IsCopying => _copier != null && !_copier.IsAsideDone(_copy);

    /// <summary>Copies the newest frame finished since the last into <paramref name="target"/>, ahead of the frame
    /// <paramref name="device"/> records; gives the frame, or 0 when none is new, the last copy still runs or the card
    /// has no memory for this one, tried again on the next call.</summary>
    /// <exception cref="ArgumentException">The device is of another card than the surface.</exception>
    public ulong CopyNewestInto(IGraphicsDevice device, ITexture target)
    {
        if (device.MainDevice != _main)
        {
            throw new ArgumentException("The surface is of another card.", nameof(device));
        }

        if (IsCopying)
        {
            return 0;
        }

        EndCopy();
        if (!_ring.Reader.TryTakeNewest(_latest, _width, _height, out var slot, out var frame))
        {
            return 0;
        }

        if (!ImportsSlots)
        {
            _staging.SetData(_ring.Reader.Pixels(slot, _width, _height));
        }

        var source = ImportsSlots ? _ring.Slots[slot] : _staging;
        try
        {
            _copy = device.SubmitCompute(() => device.CopyIntoTexture(source, target));
        }
        catch (OutOfDeviceMemoryException)
        {
            return 0;
        }
        catch (InvalidOperationException) when (device.MainDevice.IsLost)
        {
            return 0;
        }

        _latest = frame;
        _copier = device;
        if (ImportsSlots)
        {
            _ring.BeginCopy(slot);
            _copiedSlot = slot;
            _copiedFrame = frame;
        }

        // Never taken now: given back at once, but the slot just copied from and those another surface still copies.
        _ring.GiveBack(frame);
        return frame;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (IsCopying)
        {
            _copier.MainDevice.WaitIdle();
        }

        EndCopy();
        _staging?.Dispose();
        _rings.Release(_ring);
    }

    // The copy from a slot done: the slot, and the older frames no surface still copies from, given back.
    private void EndCopy()
    {
        if (_copiedSlot < 0)
        {
            return;
        }

        _ring.EndCopy(_copiedSlot, _copiedFrame);
        _copiedSlot = -1;
    }
}
