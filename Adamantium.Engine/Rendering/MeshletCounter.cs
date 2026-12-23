using System;
using Adamantium.Core;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.Rendering;

/// <summary>Counts the meshlets each frame draws: the counting task shader of <c>Meshlets.fxh</c> adds up those the
/// drawing one lets through, and the count is read once the card is done with the frame, waiting for nothing. The
/// frames come from the thread that draws; <see cref="Read"/> is for any.</summary>
internal sealed class MeshletCounter : DisposableObject
{
    private readonly IGraphicsDevice _device;
    private readonly IBuffer _drawn;
    // Reaches a frame's number once the card is done with it.
    private readonly TimelineSemaphore _done;
    private readonly uint[] _read;
    // The number of the frame that counts in each slot, from 1 on, and the meshlets it was given.
    private readonly ulong[] _frames;
    private readonly long[] _tested;
    private readonly object _sync = new();
    private ulong _frame;
    private int _slot;
    private MeshletCounts _last;
    private bool _canRead = true;

    public MeshletCounter(IGraphicsDevice device)
    {
        _device = device;
        // One more than are in flight: the last one done is there to read while a new one starts.
        var slots = (int)Math.Max(1u, device.MaxFramesInFlight) + 1;
        _read = new uint[slots];
        _frames = new ulong[slots];
        _tested = new long[slots];
        _done = ToDispose(new TimelineSemaphore(device, "Meshlets counted"));
        _drawn = ToDispose(Buffer.New(device, (ulong)slots * sizeof(uint),
            BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress, BufferMemoryUsage.ReadFromGpu));
        // The device frees both if it goes first.
        _done.Disposing += StopReading;
        _drawn.Disposing += StopReading;
    }

    /// <summary>Where the task shaders count for the frame started last.</summary>
    public ulong Address => _drawn.GetDeviceAddress() + (ulong)_slot * sizeof(uint);

    /// <summary>Starts counting for the frame the device records, from nothing.</summary>
    public void StartFrame()
    {
        lock (_sync)
        {
            _frame++;
            _slot = (int)(_frame % (ulong)_frames.Length);
            _frames[_slot] = _frame;
            _tested[_slot] = 0;
            var nothing = 0u;
            _drawn.SetData(ref nothing, (uint)_slot * sizeof(uint));
        }
    }

    /// <summary>Notes meshlets given to the task shader in the frame started last.</summary>
    public void AddTested(long meshlets)
    {
        lock (_sync)
        {
            _tested[_slot] += meshlets;
        }
    }

    /// <summary>Ends the counting of the frame started last: after its drawing ends, before it is submitted.</summary>
    public void EndFrame()
    {
        _device.BufferBarrier(_drawn, PipelineStages.AllGraphics, MemoryAccess.ShaderWrite, PipelineStages.Host,
            MemoryAccess.HostRead);
        _device.SignalTimeline(_done, _frame);
    }

    /// <summary>The counts of the last frame the card is done with.</summary>
    public MeshletCounts Read()
    {
        lock (_sync)
        {
            if (!_canRead)
            {
                return _last;
            }

            var done = _done.Value;
            var slot = (int)(done % (ulong)_frames.Length);
            if (done != 0 && _frames[slot] == done)
            {
                _drawn.GetData(_read);
                _last = new MeshletCounts(_tested[slot], _read[slot]);
            }

            return _last;
        }
    }

    // Waits for a read that goes on: what it reads is freed next.
    private void StopReading(object sender, EventArgs args)
    {
        lock (_sync)
        {
            _canRead = false;
        }
    }
}
