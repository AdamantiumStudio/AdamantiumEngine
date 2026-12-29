using System;
using System.Threading.Tasks;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>What a buffer's data calls read and write on the CPU side: into the caller's own struct, and the elements of
/// an array asked for, no more.</summary>
[TestFixture]
public class BufferDataTests
{
    private struct Sample
    {
        public int First;
        public float Second;
        public long Third;
    }

    private struct Marshaled
    {
        public bool Flag { get; set; }
    }

    private IGraphicsDevice _device;

    [SetUp]
    public void MakeDevice()
    {
        _device = GpuFixture.CreateRenderDevice();
    }

    [TearDown]
    public void ReleaseDevices()
    {
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void GetData_IntoAStruct_FillsTheCallersStruct()
    {
        var written = new Sample { First = 5, Second = 2.5f, Third = 1L << 40 };
        using var buffer = Adamantium.Graphics.Buffer.New(_device, ref written, BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.ReadFromGpu);

        var read = default(Sample);
        buffer.GetData(ref read);

        Assert.That(read, Is.EqualTo(written));
    }

    [Test]
    public void SetData_FromAnIndexWithNoCount_WritesTheRestOfTheArray()
    {
        using var buffer = Adamantium.Graphics.Buffer.New(_device, 4 * sizeof(int), BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.ReadFromGpu);
        buffer.SetData(new[] { 9, 9, 9, 9 });

        buffer.SetData(new[] { 1, 2, 3, 4 }, startIndex: 2);

        Assert.That(buffer.GetData<int>(), Is.EqualTo(new[] { 3, 4, 9, 9 }));
    }

    [Test]
    public void SetData_OfNoElements_ToAGpuOnlyBuffer_UploadsNothing()
    {
        using var buffer = Adamantium.Graphics.Buffer.New(_device, 4 * sizeof(int), BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.GpuOnly);

        Assert.DoesNotThrow(() => buffer.SetData(new[] { 1, 2, 3, 4 }, startIndex: 4));
        Assert.DoesNotThrow(() => buffer.SetData(Array.Empty<int>()));
    }

    [Test]
    public async Task GetDataAsync_GivesWhatWasWritten()
    {
        using var buffer = Adamantium.Graphics.Buffer.New(_device, new[] { 4, 5, 6 }, BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.ReadFromGpu);

        Assert.That(await buffer.GetDataAsync<int>(), Is.EqualTo(new[] { 4, 5, 6 }));
    }

    [Test]
    public void GetData_IntoAStructWithABool_Throws()
    {
        using var buffer = Adamantium.Graphics.Buffer.New(_device, 16, BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.ReadFromGpu);

        var read = default(Marshaled);
        Assert.Throws<ArgumentException>(() => buffer.GetData(ref read));
    }

    [Test]
    public void SetData_PastTheArraysEnd_Throws()
    {
        using var buffer = Adamantium.Graphics.Buffer.New(_device, 4 * sizeof(int), BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.ReadFromGpu);

        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.SetData(new[] { 1, 2, 3 }, startIndex: 1, elementCount: 3));
    }
}
