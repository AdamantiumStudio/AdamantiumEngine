using System;
using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>Memory the processor and the card share, at an address of each; Metal 4 runs only where they do.</summary>
internal sealed class MetalMemory : IDisposable
{
    private readonly MetalReleases _releases;

    public MetalMemory(Device device, MetalResidency residency, MetalReleases releases, ulong size)
    {
        Handle = device.NewBuffer(size, ResourceOptions.StorageModeShared) ??
                 throw new OutOfDeviceMemoryException($"Out of GPU memory: {size} bytes");
        Size = size;
        Address = Handle.GpuAddress;
        Contents = Handle.Contents();
        _releases = releases;
        residency.Add(Handle);
    }

    public Adamantium.Metal.Buffer Handle { get; }

    public ulong Size { get; }

    public ulong Address { get; }

    public nuint Contents { get; }

    /// <summary>Lets go of the memory; it goes once the card has done the work committed by now.</summary>
    public void Dispose() => _releases.AddListed(Handle);
}
