using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Metal;

/// <summary>The Metal back end shares surfaces within a main device, and with other processes through memory both map;
/// through handles it shares none. The surfaces are made on <paramref name="device"/>.</summary>
internal sealed class MetalSurfaceSharing(MetalGraphicsDevice device) : ISurfaceSharing
{
    public ulong HostMemoryAlignment => (ulong)Environment.SystemPageSize;

    public bool CanExport(SharedHandleType? handleType = null) => false;

    public bool CanImport(SharedHandleType? handleType = null) => handleType == SharedHandleType.HostMemory;

    public bool CanCopyFrom(SharedHandleType handleType, SurfaceFormat format) =>
        handleType == SharedHandleType.IOSurface && MetalImportedPicture.CanTake(format);

    public bool CanCopyFrom(SurfaceFormat format, ulong modifier, int planeCount, uint width, uint height) => false;

    public ISharedSurfaceImplementation CreateInDevice() => new MetalSharedSurfaceImplementation(device.MainDevice);

    public ISharedSurfaceImplementation CreateExportable(SharedHandleType? handleType) => throw NotShared();

    public ISharedSurfaceImplementation Import(SharedSurfaceDescriptor descriptor) => CanImport(descriptor.HandleType)
        ? new HostMemorySurfaceImplementation(device, device.MainDevice.ImportedFrameRings)
        : throw NotShared();

    private static NotSupportedException NotShared() =>
        new("The Metal back end shares no surfaces through handles, only through memory (SharedHandleType.HostMemory).");
}
