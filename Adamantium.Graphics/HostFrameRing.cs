using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics;

/// <summary>A ring of frames in <see cref="SharedFrameMemory"/>, as the device that makes them fills it. A slot holds a
/// frame of any size up to its own, and says the size it holds.</summary>
internal sealed unsafe class HostFrameRing : IDisposable
{
    private readonly SurfaceFormat _format;
    private readonly uint _slotCount;

    // The slots themselves, or buffers of the device's own, copied from into the slots, where it does not take them.
    private readonly IBuffer[] _buffers = [];

    /// <summary>With <paramref name="importSlots"/> false the frames go through buffers of the device's own even where it
    /// takes the slots.</summary>
    public HostFrameRing(IGraphicsDevice device, ulong slotCapacity, SurfaceFormat format, uint slotCount,
        bool importSlots = true)
    {
        Device = device;
        _format = format;
        _slotCount = slotCount;
        // The consumer imports the slots too, maybe through another graphics API: a whole page suits each.
        var alignment = Math.Max(device.SurfaceSharing.HostMemoryAlignment, (ulong)Environment.SystemPageSize);
        Memory = SharedFrameMemory.Create(slotCapacity, slotCount, alignment);
        try
        {
            Timeline = new TimelineSemaphore(device, "Host frames copied");
            if (importSlots)
            {
                _buffers = HostFrameSlots.Import(device, GetAddresses(), Memory.SlotSize, BufferUsageFlags.TransferDst);
                ImportsSlots = _buffers.Length > 0;
            }

            if (!ImportsSlots)
            {
                _buffers = new IBuffer[slotCount];
                for (var slot = 0; slot < _buffers.Length; slot++)
                {
                    _buffers[slot] = Buffer.New(device, Memory.SlotSize, BufferUsageFlags.TransferDst,
                        BufferMemoryUsage.ReadFromGpu);
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public IGraphicsDevice Device { get; }

    public SharedFrameMemory Memory { get; }

    /// <summary>Whether the card writes into the slots themselves, not through buffers of the device's own.</summary>
    public bool ImportsSlots { get; }

    /// <summary>Signaled by the device as each copy into a slot is done, with the value it was given.</summary>
    public TimelineSemaphore Timeline { get; }

    /// <summary>The bytes of a <paramref name="width"/> by <paramref name="height"/> frame of
    /// <paramref name="format"/>.</summary>
    public static ulong FrameBytes(uint width, uint height, SurfaceFormat format) =>
        (ulong)width * height * (ulong)format.SizeInBytes;

    /// <summary>Whether a <paramref name="width"/> by <paramref name="height"/> frame fits in a slot.</summary>
    public bool Fits(uint width, uint height) => FrameBytes(width, height, _format) <= Memory.SlotSize;

    /// <summary>The descriptors the consumer takes the ring's frames of this size by, one per slot; the first names the
    /// others.</summary>
    public SharedSurfaceDescriptor[] Describe(uint width, uint height)
    {
        var descriptors = new SharedSurfaceDescriptor[_slotCount];
        for (uint slot = 0; slot < _slotCount; slot++)
        {
            descriptors[slot] = new SharedSurfaceDescriptor
            {
                HandleType = SharedHandleType.HostMemory,
                MemoryPath = Memory.Path,
                MemoryOffset = Memory.SlotOffset(slot),
                CounterOffset = Memory.CounterOffset(slot),
                AllocationSize = Memory.SlotSize,
                Width = width,
                Height = height,
                Format = _format
            };
        }

        descriptors[0].BufferCount = _slotCount;
        descriptors[0].Others = descriptors[1..];
        return descriptors;
    }

    /// <summary>Says slot <paramref name="slot"/> holds frame <paramref name="frame"/> of this size, finished: the size
    /// first, so the consumer reads it with the frame.</summary>
    public void Finish(uint slot, ulong frame, uint width, uint height)
    {
        if (!ImportsSlots)
        {
            System.Buffer.MemoryCopy((void*)_buffers[slot].MapMemory(), Memory.At(Memory.SlotOffset(slot)),
                Memory.SlotSize, FrameBytes(width, height, _format));
        }

        Memory.WriteFrameSize(Memory.CounterOffset(slot), width, height);
        Memory.WriteCounter(Memory.CounterOffset(slot), frame);
    }

    /// <summary>Copies <paramref name="frame"/> into <paramref name="slot"/> in the device's current frame, after EndDraw
    /// and before Submit; <see cref="Timeline"/> reaches <paramref name="value"/> once it is done.</summary>
    public void CopyIn(IGraphicsDevice device, ITexture frame, uint slot, uint width, uint height, ulong value)
    {
        device.CopyIntoBuffer(frame, _buffers[slot], width, height);
        device.SignalTimeline(Timeline, value);
    }

    public void Dispose()
    {
        foreach (var buffer in _buffers)
        {
            buffer?.Dispose();
        }

        Timeline?.Dispose();
        Memory.Dispose();
    }

    private nuint[] GetAddresses()
    {
        var addresses = new nuint[_slotCount];
        for (uint slot = 0; slot < _slotCount; slot++)
        {
            addresses[slot] = (nuint)Memory.At(Memory.SlotOffset(slot));
        }

        return addresses;
    }
}
