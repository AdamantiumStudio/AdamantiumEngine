using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Graphics.Effects;

/// <summary>Pages of memory for what one frame uploads - constants, data, pixels; a later frame takes them again.</summary>
public sealed class DynamicBufferPool : IDisposable
{
    private const BufferUsageFlags PageUsage = BufferUsageFlags.UniformBuffer | BufferUsageFlags.TransferSrc;

    private readonly IGraphicsDevice graphicsDevice;
    private readonly ulong pageSize;
    private readonly bool hasAddresses;
    private readonly List<IBuffer> pages = new();
    private readonly List<IBuffer> takenOversized = [];
    private readonly List<IBuffer> spareOversized = [];
    private readonly ConditionalWeakTable<EffectConstantBuffer, UploadedConstants> uploads = new();

    private int currentPageIndex;
    private ulong currentOffset;
    private long generation;

    /// <summary>Pages of <paramref name="pageSize"/>; without addresses they are taken by <see cref="UploadRange"/> and
    /// <see cref="Allocate"/> alone.</summary>
    public DynamicBufferPool(IGraphicsDevice device, ulong pageSize = 2 * 1024 * 1024, bool hasAddresses = true)
    {
        graphicsDevice = device;
        this.pageSize = pageSize;
        this.hasAddresses = hasAddresses;
        pages.Add(NewPage());
    }

    /// <summary>Begins a frame: the pages are written anew from the first.</summary>
    public void Reset()
    {
        currentPageIndex = 0;
        currentOffset = 0;
        generation++;
        ReleaseUnusedOversized();
    }

    /// <summary>The device address of a copy of the buffer's data, one made this frame if it is the same.</summary>
    public ulong Upload(EffectConstantBuffer buffer, ulong alignment) => UploadCopy(buffer, alignment).Address;

    /// <summary>As <see cref="Upload"/>, but where the copy is as a page and an offset in it.</summary>
    public (IBuffer Page, ulong Offset) UploadRange(EffectConstantBuffer buffer, ulong alignment)
    {
        var copy = UploadCopy(buffer, alignment);
        return (copy.Page, copy.Offset);
    }

    /// <summary>The device address of a copy of <paramref name="data"/> in this frame's pages.</summary>
    public ulong Upload<T>(ReadOnlySpan<T> data) where T : unmanaged
    {
        var bytes = (ulong)(data.Length * Unsafe.SizeOf<T>());
        var (page, offset) = Allocate(Math.Max(bytes, 16), 16);
        page.SetData(data, (uint)offset);
        return page.GetDeviceAddress() + offset;
    }

    /// <summary>Room in this frame's pages; more than a page holds gets one of its own.</summary>
    public (IBuffer Page, ulong Offset) Allocate(ulong size, ulong alignment)
    {
        if (size > pageSize)
        {
            return (TakeOversized(size), 0);
        }

        ulong alignedOffset = (currentOffset + alignment - 1) & ~(alignment - 1);
        if (alignedOffset + size > pageSize)
        {
            currentPageIndex++;
            if (currentPageIndex >= pages.Count)
            {
                pages.Add(NewPage());
            }

            alignedOffset = 0;
        }

        IBuffer page = pages[currentPageIndex];
        currentOffset = alignedOffset + size;
        return (page, alignedOffset);
    }

    public void Dispose()
    {
        foreach (var page in pages) page.Dispose();
        pages.Clear();
        foreach (var page in spareOversized)
        {
            page.Dispose();
        }

        foreach (var page in takenOversized)
        {
            page.Dispose();
        }

        spareOversized.Clear();
        takenOversized.Clear();
    }

    private unsafe UploadedConstants UploadCopy(EffectConstantBuffer buffer, ulong alignment)
    {
        var backing = buffer.BackingBuffer;
        var data = new ReadOnlySpan<byte>(backing.DataPointer.ToPointer(), (int)backing.Size);
        if (uploads.TryGetValue(buffer, out var last) && last.Generation == generation && data.SequenceEqual(last.Data))
        {
            return last;
        }

        var (page, offset) = Allocate(backing.Size, alignment);
        page.CopyFrom(backing, offset);
        if (last == null)
        {
            last = new UploadedConstants();
            uploads.Add(buffer, last);
        }

        if (last.Data.Length != data.Length)
        {
            last.Data = new byte[data.Length];
        }

        data.CopyTo(last.Data);
        last.Generation = generation;
        last.Page = page;
        last.Offset = offset;
        last.Address = hasAddresses ? page.GetDeviceAddress() + offset : 0;
        return last;
    }

    private IBuffer NewPage() => NewPage(pageSize, BufferMemoryUsage.UploadFromCpuToGpu);

    private IBuffer NewPage(ulong size, BufferMemoryUsage memory) => Buffer.New(graphicsDevice, size,
        hasAddresses ? PageUsage | BufferUsageFlags.ShaderDeviceAddress : PageUsage, memory);

    private IBuffer TakeOversized(ulong size)
    {
        // One the last use of this pool took, of that size or twice it, is taken again.
        var rounded = BitOperations.RoundUpToPowerOf2(size);
        var spare = -1;
        for (var i = 0; i < spareOversized.Count; i++)
        {
            var room = spareOversized[i].TotalSize;
            if ((room == rounded || room == rounded * 2) && (spare < 0 || room < spareOversized[spare].TotalSize))
            {
                spare = i;
            }
        }

        IBuffer page;
        if (spare >= 0)
        {
            page = spareOversized[spare];
            spareOversized.RemoveAt(spare);
        }
        else
        {
            page = NewPage(rounded, BufferMemoryUsage.StreamFromCpuToGpu);
        }

        takenOversized.Add(page);
        return page;
    }

    private void ReleaseUnusedOversized()
    {
        foreach (var page in spareOversized)
        {
            graphicsDevice.AddToDeferDisposeQueue(page);
        }

        spareOversized.Clear();
        spareOversized.AddRange(takenOversized);
        takenOversized.Clear();
    }

    private sealed class UploadedConstants
    {
        public long Generation = -1;
        public IBuffer Page;
        public ulong Offset;
        public ulong Address;
        public byte[] Data = [];
    }
}
