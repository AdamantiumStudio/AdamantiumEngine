using System;
using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>Memory for triangles or copies ordered for rays, on the card while it lives.</summary>
internal sealed class MetalRayStructure : IDisposable
{
    private readonly MetalReleases _releases;

    public MetalRayStructure(MetalMainGraphicsDevice main, ulong size)
    {
        if (main.TakeRefusal())
        {
            throw new OutOfDeviceMemoryException($"Out of GPU memory: {size} bytes refused on purpose (RefuseMemory)");
        }

        Handle = main.Device.NewAccelerationStructure(size) ??
                 throw new OutOfDeviceMemoryException($"Out of GPU memory: {size} bytes to trace rays through");
        Size = size;
        Id = Handle.GpuResourceID;
        _releases = main.Releases;
        main.Residency.Add(Handle);
    }

    public AccelerationStructure Handle { get; }

    public ulong Size { get; }

    public ResourceID Id { get; }

    /// <summary>One built as <paramref name="descriptor"/> says, aside from any frame.</summary>
    public static MetalRayStructure BuildAside(MetalMainGraphicsDevice main, AccelerationStructureDescriptor descriptor)
    {
        var sizes = main.Device.AccelerationStructureSizes(descriptor);
        var structure = new MetalRayStructure(main, sizes.AccelerationStructureSize);
        try
        {
            var scratch = main.AllocateMemory(sizes.BuildScratchBufferSize);
            main.Asides.RunWith(scratch, commands => commands.OpenCompute().BuildAccelerationStructure(
                structure.Handle, descriptor,
                new BufferRange { BufferAddress = scratch.Address, Length = scratch.Size }));
            return structure;
        }
        catch
        {
            structure.Dispose();
            throw;
        }
    }

    /// <summary>Lets go of it; it goes once the card has done the work committed by now.</summary>
    public void Dispose() => _releases.AddListed(Handle);
}
