using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.MetalTests;

/// <summary>Frames broken off and memory let go of early: Metal keeps nothing alive for the card itself.</summary>
[TestFixture]
public class FrameTests
{
    private const ulong TwoSeconds = 2_000_000_000;

    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;
    private RenderTarget _target;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _device = _metal.CreateRenderDevice();
        _target = RenderTarget.New(_device, 16, 16, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
    }

    [TearDown]
    public void CloseCard() => _metal?.Dispose();

    [Test]
    public void MemoryLetGoOfUnderACopy_IsThereUntilTheCopyIsDone()
    {
        var values = new uint[16 * 1024 * 1024];
        Array.Fill(values, 7u);
        var size = (ulong)values.Length * sizeof(uint);
        using var written = Buffer.New(_device, size, BufferUsageFlags.StorageBuffer);
        using var read = Buffer.New(_device, size, BufferUsageFlags.StorageBuffer, BufferMemoryUsage.ReadFromGpu);
        _device.DeviceWaitIdle();
        var before = _metal.MemoryBlockBytes;

        // No frame is in flight, but the copies are; what they read goes once they are done.
        written.SetDataAside(values);
        _metal.ReleaseRetired();
        read.Implementation.CopyFromAside(written, size);
        _device.DeviceWaitIdle();

        Assert.That(Array.TrueForAll(read.GetData<uint>(), value => value == 7), Is.True);
        _metal.ReleaseRetired();
        Assert.That(_metal.MemoryBlockBytes, Is.LessThanOrEqualTo(before));
        Assert.That(_metal.IsLost, Is.False);
    }

    // The process may free its memory next: the card must be done with it by then.
    [Test]
    public unsafe void MemoryOfTheProcess_IsWrittenByTheTimeItsBufferIsGone()
    {
        const uint side = 4096;
        const nuint size = side * side * 4;
        using var drawn = RenderTarget.New(_device, side, side, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
        var memory = NativeMemory.AlignedAlloc(size, (nuint)Environment.SystemPageSize);
        try
        {
            NativeMemory.Clear(memory, size);
            var buffer = Buffer.ImportHostMemory(_device, (nuint)memory, size, BufferUsageFlags.TransferDst);
            _device.ClearColor = Colors.White;
            _device.SetRenderTargets(drawn);
            Assert.That(_device.BeginDraw(), Is.True);
            _device.EndDraw();
            _device.CopyIntoBuffer(drawn, buffer, side, side);
            _device.Submit();
            _device.FrameEnded();

            buffer.Dispose();

            Assert.That(new ReadOnlySpan<uint>(memory, (int)(side * side)).IndexOfAnyExcept(uint.MaxValue),
                Is.EqualTo(-1));
            Assert.That(_metal.IsLost, Is.False);
        }
        finally
        {
            _device.DeviceWaitIdle();
            NativeMemory.AlignedFree(memory);
        }
    }

    // As an application does that has nothing to draw: it lets go of what its last frame read, and draws no more.
    [Test]
    public void MemoryRetiredByTheLastFrame_IsFreeOnceItIsDone_WithNoWorkAfterIt()
    {
        const int size = 64 * 1024 * 1024;
        var before = _metal.MemoryBlockBytes;
        var buffer = Buffer.New(_device, size, BufferUsageFlags.StorageBuffer);
        Begin(Colors.Red);
        _device.AddToDeferDisposeQueue(buffer);
        End();
        _device.WaitForFramesInFlight(TwoSeconds);

        _metal.ReleaseRetired();

        Assert.That(_metal.MemoryBlockBytes, Is.LessThan(before + size));
    }

    // As where a draw throws and the loop goes on: the frame is never submitted, and still counted as ended.
    [Test]
    public void AFrameBrokenOff_LeavesTheNextOnesWhole()
    {
        for (var frame = 0; frame < 2 * _device.MaxFramesInFlight + 1; frame++)
        {
            Begin(Colors.Red);
            _device.FrameEnded();
        }

        Assert.That(Draw(Colors.Green), Is.EqualTo(Colors.Green));
        Assert.That(_metal.IsLost, Is.False);
    }

    // No two frames take the card the same time to the nanosecond: a time told again is one never taken.
    [Test]
    public void TheCardsTime_IsTakenOfEveryFrame()
    {
        var times = new HashSet<double>();
        for (var frame = 0; frame < 10 * _device.MaxFramesInFlight; frame++)
        {
            Draw(Colors.Green);
            times.Add(_device.LastGpuFrameMs);
        }

        Assert.That(times, Has.Count.GreaterThan(3 * _device.MaxFramesInFlight));
    }

    [Test]
    public void AWaitForWhatNoFrameMakes_StopsNoFrame()
    {
        using var timeline = new TimelineSemaphore(_device, "made");
        Begin(Colors.Red);
        _device.SignalTimeline(timeline, 1);
        _device.FrameEnded();

        Begin(Colors.Green);
        _device.WaitForTimeline(timeline, 1, PipelineStages.FragmentShader);
        End();

        Assert.That(_device.WaitForFramesInFlight(TwoSeconds), Is.EqualTo(GraphicsResult.Success));
    }

    [Test]
    public void ASignalOfAFrameBrokenOff_GoesWithTheNext_UnlessItsTimelineIsGone()
    {
        using var alive = new TimelineSemaphore(_device, "alive");
        var gone = new TimelineSemaphore(_device, "gone");
        Begin(Colors.Red);
        _device.SignalTimeline(alive, 2);
        _device.SignalTimeline(gone, 2);
        _device.FrameEnded();
        gone.Dispose();
        _metal.ReleaseRetired();

        Begin(Colors.Green);
        End();
        _device.DeviceWaitIdle();

        Assert.That(() => alive.Value, Is.EqualTo(2).After(1000, 5));
        Assert.That(_metal.IsLost, Is.False);
    }

    [Test]
    public void ASignal_IsReachedOnceItsFrameIsDone()
    {
        using var timeline = new TimelineSemaphore(_device, "made");
        Begin(Colors.Red);
        _device.SignalTimeline(timeline, 3);
        Assert.That(timeline.Value, Is.Zero);
        End();
        _device.DeviceWaitIdle();

        Assert.That(() => timeline.Value, Is.EqualTo(3).After(1000, 5));
    }

    [Test]
    public void APartOutsideATexture_IsRefused()
    {
        using var small = RenderTarget.New(_device, 8, 8, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
        Begin(Colors.Red);

        Assert.That(() => _device.CopyRegion(_target, new Rectangle<int>(0, 0, 16, 16), small,
            new Rectangle<int>(4, 4, 8, 8), TextureFilter.Linear), Throws.ArgumentException);
        End();
    }

    private Color Draw(Color color)
    {
        Begin(color);
        End();
        using var image = _target.ToImage();
        return TextureTests.ReadPixel(image);
    }

    private void Begin(Color color)
    {
        _device.ClearColor = color;
        _device.SetRenderTargets(_target);
        Assert.That(_device.BeginDraw(), Is.True);
    }

    private void End()
    {
        _device.EndDraw();
        _device.Submit();
        _device.FrameEnded();
    }
}
