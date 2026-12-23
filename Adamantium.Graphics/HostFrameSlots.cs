using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics;

/// <summary>The slots of a ring of frames in memory of the process as buffers of a device.</summary>
internal static class HostFrameSlots
{
    /// <summary>Buffers over slots of <paramref name="size"/> bytes at <paramref name="addresses"/>; none where the device
    /// does not take that memory.</summary>
    public static IBuffer[] Import(IGraphicsDevice device, nuint[] addresses, ulong size, BufferUsageFlags usage)
    {
        if (device.SurfaceSharing.HostMemoryAlignment == 0)
        {
            return [];
        }

        var slots = new IBuffer[addresses.Length];
        try
        {
            for (var slot = 0; slot < slots.Length; slot++)
            {
                slots[slot] = Buffer.ImportHostMemory(device, addresses[slot], size, usage);
            }
        }
        catch (Exception exception)
        {
            foreach (var slot in slots)
            {
                slot?.Dispose();
            }

            // Only the driver knows which memory it takes: the frames then go through buffers of the device's own.
            if (exception is NotSupportedException)
            {
                return [];
            }

            throw;
        }

        return slots;
    }
}
