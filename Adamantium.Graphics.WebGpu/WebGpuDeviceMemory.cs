using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The one buffer shaders read by address: the address of what lies in it is its offset there.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuDeviceMemory : IDisposable
{
    private const ulong Alignment = 256;
    private const ulong FirstSize = 4UL << 20;

    private const GpuBufferUsage Usage = GpuBufferUsage.Storage | GpuBufferUsage.Uniform | GpuBufferUsage.Vertex |
                                         GpuBufferUsage.Index | GpuBufferUsage.Indirect | GpuBufferUsage.CopySrc |
                                         GpuBufferUsage.CopyDst;

    private readonly WebGpuMainGraphicsDevice _main;
    private readonly List<(ulong Offset, ulong Size)> _free = [];

    public WebGpuDeviceMemory(WebGpuMainGraphicsDevice main)
    {
        _main = main;
        Size = ulong.Min(FirstSize, main.GraphicsAdapter.MaxDeviceMemory);
        Buffer = CreateBuffer(Size);

        // Nothing lies at the start: the address 0 is that of nothing.
        _free.Add((Alignment, Size - Alignment));
    }

    public GpuBuffer Buffer { get; private set; }

    public ulong Size { get; private set; }

    /// <summary>The address of <paramref name="size"/> bytes no one else has.</summary>
    public ulong Allocate(ulong size)
    {
        size = RoundUp(size);
        var found = _free.FindIndex(range => range.Size >= size);
        if (found < 0)
        {
            Grow(size);
            found = _free.Count - 1;
        }

        var (offset, length) = _free[found];
        if (length == size)
        {
            _free.RemoveAt(found);
        }
        else
        {
            _free[found] = (offset + size, length - size);
        }

        return offset;
    }

    /// <summary>Gives back what <see cref="Allocate"/> gave for the same size.</summary>
    public void Free(ulong offset, ulong size)
    {
        size = RoundUp(size);
        var next = _free.FindIndex(range => range.Offset > offset);
        if (next < 0)
        {
            next = _free.Count;
        }

        if (next < _free.Count && _free[next].Offset == offset + size)
        {
            size += _free[next].Size;
            _free.RemoveAt(next);
        }

        if (next > 0 && _free[next - 1].Offset + _free[next - 1].Size == offset)
        {
            _free[next - 1] = (_free[next - 1].Offset, _free[next - 1].Size + size);
            return;
        }

        _free.Insert(next, (offset, size));
    }

    public void Dispose() => Buffer.Dispose();

    private static ulong RoundUp(ulong size) => (ulong.Max(size, 1) + Alignment - 1) / Alignment * Alignment;

    private GpuBuffer CreateBuffer(ulong size) => _main.Device.CreateBuffer(new GpuBufferDescriptor
    {
        Size = size, Usage = Usage, Label = "DeviceMemory"
    });

    private void Grow(ulong size)
    {
        var largest = _main.GraphicsAdapter.MaxDeviceMemory / Alignment * Alignment;
        var freeAtEnd = _free.Count > 0 && _free[^1].Offset + _free[^1].Size == Size ? _free[^1].Size : 0;
        var needed = Size + size - freeAtEnd;
        if (needed > largest)
        {
            throw new OutOfDeviceMemoryException(
                $"Out of GPU memory: {size} bytes more than the {Size} in use; a shader reaches {largest} at most.");
        }

        // What frames under way have a compute shader write goes into the old buffer: it is there before the copy.
        foreach (WebGpuGraphicsDevice device in _main.GraphicsDevices)
        {
            device.SubmitMemoryWrites();
        }

        var grown = ulong.Min(ulong.Max(Size * 2, needed), largest);
        var before = Buffer;
        _main.Device.PushErrorScope(GpuErrorFilter.OutOfMemory);
        var after = CreateBuffer(grown);
        _ = ReportRefusalAsync(_main.Device.PopErrorScopeAsync(), grown);
        var encoder = _main.Device.CreateCommandEncoder();
        encoder.CopyBufferToBuffer(before, 0, after, 0, Size);
        _main.Device.Queue.Submit(encoder.Finish());
        Buffer = after;

        // The frame being recorded may read the old buffer still.
        _main.RetireResource(before);
        var added = Size;
        Size = grown;
        Free(added, grown - added);
    }

    private async Task ReportRefusalAsync(Task<GpuError> refusal, ulong size)
    {
        // A card with no room says so only after more was written: all of it is lost, as with the device itself.
        using var error = await refusal;
        if (error != null && !_main.IsDisposed)
        {
            _main.ReportLost($" Out of GPU memory: {size} bytes for the device memory. {error.Message}");
        }
    }
}
