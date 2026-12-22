using System;
using System.Threading.Tasks;
using Adamantium.Core;

namespace Adamantium.Graphics.Core;

/// <summary>A buffer on its graphics device: the memory the backend makes for it and copies into.</summary>
public interface IBufferImplementation : IDisposable
{
    ulong DeviceMemoryBytes { get; }

    nuint MappedPointer { get; }

    /// <summary>Makes the buffer of <paramref name="size"/> bytes for <paramref name="usage"/> in <paramref name="memory"/>.</summary>
    void Create(ulong size, BufferUsageFlags usage, MemoryPropertyFlags memory);

    /// <summary>Makes the buffer over the process's memory at <paramref name="address"/>, which may be freed once this is
    /// disposed; throws <see cref="NotSupportedException"/> when the device does not take it.</summary>
    void ImportHostMemory(nuint address, ulong size, BufferUsageFlags usage);

    /// <summary>Copies <paramref name="data"/> into the buffer at <paramref name="offset"/> and waits for it.</summary>
    void Write(DataPointer data, ulong offset);

    /// <summary>Copies <paramref name="size"/> bytes of <paramref name="source"/> in ahead of the frame being recorded.</summary>
    void CopyFromAside(IBuffer source, ulong size);

    /// <summary>The first <paramref name="size"/> bytes, once the card has done what was submitted.</summary>
    Task<byte[]> ReadAsync(ulong size);

    /// <summary>The buffer's address on the device.</summary>
    ulong GetDeviceAddress();
}
