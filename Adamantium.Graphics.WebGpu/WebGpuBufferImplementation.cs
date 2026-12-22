using System;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>A buffer on WebGPU: a range of the device memory if it has an address, else a buffer of its own.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuBufferImplementation : IBufferImplementation
{
    private const BufferUsageFlags Addressed = BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress;

    private readonly WebGpuMainGraphicsDevice _main;
    private GpuBuffer _own;
    private ulong _size;
    private ulong _length;
    private bool _isAddressed;

    public WebGpuBufferImplementation(WebGpuMainGraphicsDevice main)
    {
        _main = main;
    }

    public GpuBuffer Handle => _isAddressed ? _main.DeviceMemory.Buffer : _own;

    public ulong Offset { get; private set; }

    public ulong DeviceMemoryBytes => _size;

    public nuint MappedPointer =>
        throw new NotSupportedException("A browser maps no GPU memory: write with SetData, read with GetDataAsync.");

    public void Create(ulong size, BufferUsageFlags usage, MemoryPropertyFlags memory)
    {
        if (_size != 0)
        {
            throw new InvalidOperationException("The buffer is made already.");
        }

        if (_main.TakeRefusal())
        {
            throw new OutOfDeviceMemoryException($"Out of GPU memory: {size} bytes refused on purpose (RefuseMemory)");
        }

        var whole = InWords(ulong.Max(size, 1));
        if ((usage & Addressed) != 0)
        {
            Offset = _main.DeviceMemory.Allocate(whole);
            _isAddressed = true;
        }
        else
        {
            _own = _main.Device.CreateBuffer(new GpuBufferDescriptor { Size = whole, Usage = UsageOf(usage) });
        }

        _size = whole;
        _length = size;
    }

    public void ImportHostMemory(nuint address, ulong size, BufferUsageFlags usage) =>
        throw new NotSupportedException("A browser gives its GPU no memory of the process.");

    public unsafe void Write(DataPointer data, ulong offset)
    {
        if (data.Size == 0)
        {
            return;
        }

        CheckWords(data.Size, offset);
        var whole = data.Size / 4 * 4;
        var tail = data.Size - whole;
        var queue = _main.Device.Queue;
        var bytes = new ReadOnlySpan<byte>(data.Pointer.ToPointer(), checked((int)data.Size));
        if (whole > 0)
        {
            queue.WriteBuffer(Handle, Offset + offset, bytes[..(int)whole]);
        }

        if (tail > 0)
        {
            Span<byte> last = stackalloc byte[4];
            last.Clear();
            bytes[(int)whole..].CopyTo(last);
            queue.WriteBuffer(Handle, Offset + offset + whole, last);
        }
    }

    public void CopyFromAside(IBuffer source, ulong size)
    {
        CheckWords(size, 0);
        var from = source.WebGpu;
        var encoder = _main.Device.CreateCommandEncoder();
        encoder.CopyBufferToBuffer(from.Handle, from.Offset, Handle, Offset, InWords(size));
        _main.Device.Queue.Submit(encoder.Finish());
    }

    public async Task<byte[]> ReadAsync(ulong size)
    {
        var length = InWords(size);
        using var copy = _main.CreateReadBackBuffer(length);
        var encoder = _main.Device.CreateCommandEncoder();
        encoder.CopyBufferToBuffer(Handle, Offset, copy, 0, length);
        _main.Device.Queue.Submit(encoder.Finish());
        await copy.MapAsync(GpuMapMode.Read);
        var bytes = new byte[size];
        copy.ReadMappedRange(bytes);
        return bytes;
    }

    public ulong GetDeviceAddress() => _isAddressed
        ? Offset
        : throw new InvalidOperationException("Only a buffer made for StorageBuffer has an address on WebGPU.");

    public void Dispose()
    {
        if (_isAddressed)
        {
            _main.DeviceMemory.Free(Offset, _size);
            _isAddressed = false;
        }

        _own?.Dispose();
        _own = null;
        _size = 0;
    }

    private static ulong InWords(ulong size) => (size + 3) / 4 * 4;

    private void CheckWords(ulong size, ulong offset)
    {
        // The rest of the last word is no one's only past the buffer's own end.
        if (offset % 4 != 0 || size % 4 != 0 && offset + size != _length)
        {
            throw new NotSupportedException(
                $"WebGPU writes whole words of 4 bytes: {size} bytes at {offset} of {_length} are not.");
        }
    }

    private static GpuBufferUsage UsageOf(BufferUsageFlags usage)
    {
        var made = GpuBufferUsage.CopySrc | GpuBufferUsage.CopyDst;
        if (usage.HasFlag(BufferUsageFlags.UniformBuffer)) made |= GpuBufferUsage.Uniform;
        if (usage.HasFlag(BufferUsageFlags.IndexBuffer)) made |= GpuBufferUsage.Index;
        if (usage.HasFlag(BufferUsageFlags.VertexBuffer)) made |= GpuBufferUsage.Vertex;
        if (usage.HasFlag(BufferUsageFlags.IndirectBuffer)) made |= GpuBufferUsage.Indirect;
        return made;
    }
}
