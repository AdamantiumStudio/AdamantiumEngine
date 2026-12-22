using System;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Metal;

/// <summary>The Metal back end shares surfaces within a main device, and none with other processes or APIs yet.</summary>
internal sealed class MetalSurfaceSharing(MetalMainGraphicsDevice main) : ISurfaceSharing
{
    public bool CanExport(SharedHandleType? handleType = null) => false;

    public bool CanImport(SharedHandleType? handleType = null) => false;

    public bool CanCopyFrom(SharedHandleType handleType, SurfaceFormat format) => false;

    public bool CanCopyFrom(SurfaceFormat format, ulong modifier, int planeCount, uint width, uint height) => false;

    public ISharedSurfaceImplementation CreateInDevice() => new MetalSharedSurfaceImplementation(main);

    public ISharedSurfaceImplementation CreateExportable(SharedHandleType? handleType) => throw NotShared();

    public ISharedSurfaceImplementation Import(SharedSurfaceDescriptor descriptor) => throw NotShared();

    public ISharedSurfaceProducer CreateHostMemoryProducer(ISharedSurfaceConsumer consumer, SurfaceFormat format,
        uint largestWidth = 0, uint largestHeight = 0, uint slotCount = 3) => throw NotShared();

    private static NotSupportedException NotShared() => 
        new("The Metal back end shares no surfaces with other processes or APIs yet.");
}
