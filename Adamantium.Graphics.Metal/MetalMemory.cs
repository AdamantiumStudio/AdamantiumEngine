using System;
using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>Memory the processor and the card share, at an address of each; Metal 4 runs only where they do.</summary>
internal sealed class MetalMemory : IDisposable
{
    private readonly MetalReleases _releases;
    private readonly bool _isOfProcess;

    public MetalMemory(Device device, MetalResidency residency, MetalReleases releases, ulong size)
        : this(residency, releases, size, device.NewBuffer(size, ResourceOptions.StorageModeShared) ??
                                          throw new OutOfDeviceMemoryException($"Out of GPU memory: {size} bytes"))
    {
    }

    /// <summary>The process's own memory at <paramref name="address"/>, in whole pages, used by the card in place.</summary>
    /// <exception cref="NotSupportedException">Metal does not take that memory.</exception>
    public MetalMemory(Device device, MetalResidency residency, MetalReleases releases, nuint address, ulong size)
        : this(residency, releases, size, device.NewBuffer(address, size, ResourceOptions.StorageModeShared, null) ??
                                          throw new NotSupportedException(
                                              $"Metal takes no {size} bytes of the process at 0x{address:X}."))
    {
        _isOfProcess = true;
    }

    private MetalMemory(MetalResidency residency, MetalReleases releases, ulong size, Adamantium.Metal.Buffer handle)
    {
        Handle = handle;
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

    /// <summary>Lets go of the memory; it goes once the card has done the work committed by now. The process's own is
    /// waited for, since its owner may free it next.</summary>
    public void Dispose()
    {
        if (_isOfProcess)
        {
            _releases.ReleaseNow(Handle);
        }
        else
        {
            _releases.AddListed(Handle);
        }
    }
}
