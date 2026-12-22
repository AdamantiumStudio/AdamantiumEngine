using Adamantium.Imaging;

namespace Adamantium.Graphics.Core;

/// <summary>How a device shares surfaces, and the back end's side of each surface it makes.</summary>
public interface ISurfaceSharing
{
    /// <summary>What the start and size of the process's memory are multiples of for the card to use it in place; 0 when
    /// it uses none.</summary>
    ulong HostMemoryAlignment { get; }

    /// <summary>Whether surfaces are exported through handles of this type, the platform's by default.</summary>
    bool CanExport(SharedHandleType? handleType = null);

    /// <summary>Whether surfaces shared through handles of this type are imported, the platform's by default.</summary>
    bool CanImport(SharedHandleType? handleType = null);

    /// <summary>Whether another API's texture shared through <paramref name="handleType"/> is copied from.</summary>
    bool CanCopyFrom(SharedHandleType handleType, SurfaceFormat format);

    /// <summary>Whether a DMA-BUF of this format, layout and size is copied from.</summary>
    bool CanCopyFrom(SurfaceFormat format, ulong modifier, int planeCount, uint width, uint height);

    /// <summary>The side of a surface shared within the device's logical device, with no handle.</summary>
    ISharedSurfaceImplementation CreateInDevice();

    /// <summary>The side of a surface exported through handles of this type, the platform's by default.</summary>
    ISharedSurfaceImplementation CreateExportable(SharedHandleType? handleType);

    /// <summary>The side of one surface of <paramref name="descriptor"/>, imported from its producer.</summary>
    ISharedSurfaceImplementation Import(SharedSurfaceDescriptor descriptor);
}
