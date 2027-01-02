using System;
using System.Linq;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Graphics.Vulkan;
using Adamantium.Vulkan.Core;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A buffer the CPU cannot see, filled without waiting for the card, holds its data for the work submitted after.</summary>
[TestFixture]
public class BufferAsideTests
{
    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void DataSetAside_IsThere_ForTheWorkSubmittedAfter()
    {
        var device = GpuFixture.CreateRenderDevice();
        var data = Enumerable.Range(1, 4096).ToArray();
        var size = (ulong)(data.Length * sizeof(int));
        using var target = Buffer.New(device, size, BufferUsageFlags.StorageBuffer | BufferUsageFlags.TransferSrc);
        using var read = Buffer.New(device, size, BufferUsageFlags.TransferDst, BufferMemoryUsage.ReadFromGpu);

        target.SetDataAside(data);
        var submitted = GpuFixture.Main.DeviceOf(device).SubmitAside(
            commands => commands.CopyBuffer(target.GetBuffer(), read.GetBuffer(), 1, new BufferCopy { Size = size }), [], []);
        device.DeviceWaitIdle();

        Assert.Multiple(() =>
        {
            Assert.That(submitted, Is.EqualTo(Result.Success));
            Assert.That(read.GetData<int>(), Is.EqualTo(data));
        });
    }

    [Test]
    public void MoreDataThanTheBufferHolds_IsRefused()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var target = Buffer.New(device, 16, BufferUsageFlags.StorageBuffer);

        Assert.That(() => target.SetDataAside(new int[5]), Throws.ArgumentException);
    }

    [Test]
    public void PartOfABuffer_IsReadIntoASpan_AndNothingPastItsEnd()
    {
        var device = GpuFixture.CreateRenderDevice();
        using var buffer = Buffer.New(device, 16, BufferUsageFlags.StorageBuffer, BufferMemoryUsage.ReadFromGpu);
        buffer.SetData(new[] { 1, 2, 3, 4 });
        var read = new int[3];

        buffer.GetData(read.AsSpan(1), 4);

        Assert.That(read, Is.EqualTo(new[] { 0, 2, 3 }));
        Assert.That(() => buffer.GetData(read.AsSpan(), 8), Throws.ArgumentException);
    }
}
