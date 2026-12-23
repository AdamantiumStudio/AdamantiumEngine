using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics;

/// <summary>A ring of frames in memory of the process as a main device's surfaces take it: mapped and imported once for
/// all of them, whatever their size. <see cref="ImportedFrameRings"/> opens it and disposes it.</summary>
internal sealed class ImportedFrameRing : IDisposable
{
    private readonly int[] _copying;

    public ImportedFrameRing(string path, HostFrameReader reader, IBuffer[] slots)
    {
        Path = path;
        Reader = reader;
        Slots = slots;
        _copying = new int[reader.SlotCount];
    }

    /// <summary>The file the ring is shared through.</summary>
    public string Path { get; }

    public HostFrameReader Reader { get; }

    /// <summary>The slots imported as buffers; none where the device does not take the process's memory.</summary>
    public IBuffer[] Slots { get; }

    public int Holders { get; set; }

    /// <summary>Says a copy from <paramref name="slot"/> was submitted: it is not given back until
    /// <see cref="EndCopy"/>.</summary>
    public void BeginCopy(int slot) => _copying[slot]++;

    /// <summary>Says the copy from <paramref name="slot"/> is done, and gives back <paramref name="frame"/> and the older
    /// frames no surface still copies from.</summary>
    public void EndCopy(int slot, ulong frame)
    {
        _copying[slot]--;
        GiveBack(frame);
    }

    /// <summary>Gives back <paramref name="frame"/> and the older frames no surface still copies from.</summary>
    public void GiveBack(ulong frame) => Reader.GiveBack(frame, _copying);

    public void Dispose()
    {
        foreach (var slot in Slots)
        {
            slot.Dispose();
        }

        Reader.Dispose();
    }
}
