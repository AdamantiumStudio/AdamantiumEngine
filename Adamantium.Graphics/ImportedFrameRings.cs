using System.Collections.Generic;
using System.Threading;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics;

/// <summary>The rings of frames in memory of the process a main device's surfaces show, each opened once and kept while a
/// surface holds it: one whose frames change size is not mapped and imported again.</summary>
internal sealed class ImportedFrameRings
{
    private readonly Lock _sync = new();
    private readonly Dictionary<string, ImportedFrameRing> _open = new();

    /// <summary>The ring <paramref name="descriptor"/> names, opened on <paramref name="main"/> unless a surface holds it
    /// already; each hold is ended by <see cref="Release"/>.</summary>
    public ImportedFrameRing Hold(IMainGraphicsDevice main, SharedSurfaceDescriptor descriptor)
    {
        lock (_sync)
        {
            if (!_open.TryGetValue(descriptor.MemoryPath, out var ring))
            {
                ring = Open(main, descriptor);
                _open.Add(ring.Path, ring);
            }

            ring.Holders++;
            return ring;
        }
    }

    /// <summary>Lets go of the ring held; the last to let go of it closes it.</summary>
    public void Release(ImportedFrameRing ring)
    {
        lock (_sync)
        {
            if (--ring.Holders > 0)
            {
                return;
            }

            _open.Remove(ring.Path);
        }

        ring.Dispose();
    }

    private static ImportedFrameRing Open(IMainGraphicsDevice main, SharedSurfaceDescriptor descriptor)
    {
        var reader = new HostFrameReader(descriptor);
        try
        {
            var addresses = new nuint[reader.SlotCount];
            for (var slot = 0; slot < addresses.Length; slot++)
            {
                addresses[slot] = reader.SlotAddress(slot);
            }

            // Of the device that lasts as long as the main one: surfaces of any other may hold the ring.
            var slots = HostFrameSlots.Import(main.ResourceLoaderDevice, addresses, reader.SlotSize,
                BufferUsageFlags.TransferSrc);
            return new ImportedFrameRing(descriptor.MemoryPath, reader, slots);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }
}
