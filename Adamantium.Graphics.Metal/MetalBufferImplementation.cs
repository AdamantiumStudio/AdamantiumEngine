using System;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Metal;

/// <summary>A buffer on Metal: shared memory, written in place unless the card may still be reading it.</summary>
internal sealed class MetalBufferImplementation(MetalMainGraphicsDevice main) : IBufferImplementation
{
    private MetalMemory _memory;
    private bool _isHostVisible;
    private ulong _madeAfter;

    public MetalMemory Memory => _memory ?? throw new ObjectDisposedException(nameof(IBuffer));

    /// <summary>What was allocated for the buffer: nothing for one over the process's memory.</summary>
    public ulong DeviceMemoryBytes { get; private set; }

    public nuint MappedPointer => Memory.Contents;

    public void Create(ulong size, BufferUsageFlags usage, MemoryPropertyFlags memory)
    {
        CheckNotMade();
        if (main.TakeRefusal())
        {
            throw new OutOfDeviceMemoryException($"Out of GPU memory: {size} bytes refused on purpose (RefuseMemory)");
        }

        _isHostVisible = memory.HasFlag(MemoryPropertyFlags.HostVisible);
        _madeAfter = main.Queue.Last;
        _memory = main.AllocateMemory(ulong.Max(size, 1));
        DeviceMemoryBytes = _memory.Size;
    }

    public void ImportHostMemory(nuint address, ulong size, BufferUsageFlags usage)
    {
        CheckNotMade();
        _isHostVisible = true;
        _memory = main.ImportHostMemory(address, size);
    }

    public void Write(DataPointer data, ulong offset)
    {
        if (data.Size == 0)
        {
            return;
        }

        if (_isHostVisible || main.Queue.Last == _madeAfter || main.Queue.IsIdle)
        {
            Copy(data, Memory.Contents + (nuint)offset);
            return;
        }

        WriteAside(data, offset);
    }

    /// <summary>Apart from <see cref="Write"/>, which every draw calls: a lambda would cost it memory each time.</summary>
    private void WriteAside(DataPointer data, ulong offset)
    {
        var staging = main.AllocateMemory(data.Size);
        Copy(data, staging.Contents);
        main.Asides.RunWith(staging, commands =>
            commands.OpenCompute().CopyFromBuffer(staging.Handle, 0, Memory.Handle, offset, staging.Size));
    }

    public void CopyFromAside(IBuffer source, ulong size) => main.Asides.Run(commands =>
        commands.OpenCompute().CopyFromBuffer(source.Metal.Memory.Handle, 0, Memory.Handle, 0, size));

    public async Task<byte[]> ReadAsync(ulong size)
    {
        var number = main.Queue.Last;
        await Task.Run(() => main.Queue.Wait(number));
        return Read(checked((int)size));
    }

    public ulong GetDeviceAddress() => Memory.Address;

    public void Dispose()
    {
        _memory?.Dispose();
        _memory = null;
        DeviceMemoryBytes = 0;
    }

    private void CheckNotMade()
    {
        if (_memory != null)
        {
            throw new InvalidOperationException("The buffer is made already.");
        }
    }

    private static unsafe void Copy(DataPointer data, nuint into) =>
        System.Buffer.MemoryCopy(data.Pointer.ToPointer(), (void*)into, data.Size, data.Size);

    private unsafe byte[] Read(int size) => new ReadOnlySpan<byte>((void*)Memory.Contents, size).ToArray();
}
