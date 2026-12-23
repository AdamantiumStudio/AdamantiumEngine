using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;
using TextureDimension = Adamantium.Imaging.TextureDimension;

namespace Adamantium.Engine.MetalTests;

/// <summary>Frames that go through memory both sides map, each side a card opened for itself as in a process of its own,
/// through Metal or Vulkan.</summary>
[TestFixture(true, true)]
[TestFixture(true, false)]
[TestFixture(false, true)]
public class HostMemorySurfaceTests(bool isGameOnMetal, bool isPanelOnMetal)
{
    private const uint Width = 37;
    private const uint Height = 19;

    private static readonly SurfaceFormat Format = SurfaceFormat.R8G8B8A8.UNorm;

    private IMainGraphicsDevice _gameCard;
    private IMainGraphicsDevice _panelCard;
    private IGraphicsDevice _game;
    private IGraphicsDevice _panel;
    private RenderTarget _shown;

    [SetUp]
    public void OpenCards()
    {
        _gameCard = isGameOnMetal ? Cards.OpenMetal() : Cards.OpenVulkan();
        _panelCard = isPanelOnMetal ? Cards.OpenMetal() : Cards.OpenVulkan();
        _game = _gameCard.CreateRenderDevice();
        _panel = _panelCard.CreateRenderDevice();
        _shown = CreateTarget(_panel, Width, Height);
    }

    [TearDown]
    public void CloseCards()
    {
        _panelCard?.Dispose();
        _gameCard?.Dispose();
    }

    [Test]
    public void TheCard_IsTheSame_WhicheverApiOpensIt()
    {
        Assert.That(_gameCard.GraphicsAdapter.DeviceUuid, Is.Not.EqualTo(Guid.Empty));
        Assert.That(_panelCard.GraphicsAdapter.DeviceUuid, Is.EqualTo(_gameCard.GraphicsAdapter.DeviceUuid));
    }

    [Test]
    public void AFrame_ComesTexelForTexel_AndSoDoesOneOfAnotherSize()
    {
        var panel = new Panel();
        using var producer = new HostMemorySurfaceProducer(panel, Format, Width, Height);
        using var drawn = CreateTarget(_game, Width, Height);
        using var halfDrawn = CreateTarget(_game, Width / 2, Height / 2);
        var picture = MakePicture(Width, Height);
        var halfPicture = MakePicture(Width / 2, Height / 2);

        ProducePicture(producer, drawn, picture);
        var whole = panel.Bound;
        using var taken = SharedSurface.Import(_panel, whole);
        Show(taken);
        ProducePicture(producer, halfDrawn, halfPicture);
        var half = panel.Bound;
        using var halfTaken = SharedSurface.Import(_panel, half);
        Show(halfTaken);

        Assert.That(ReadCopy(taken), Is.EqualTo(picture));
        Assert.That(ReadCopy(halfTaken), Is.EqualTo(halfPicture));
        Assert.That(half.MemoryPath, Is.EqualTo(whole.MemoryPath), "a smaller size is the same memory");
        AssertNoneLost();
    }

    [Test]
    public void AFrameLargerThanTheSlots_ComesThroughANewRing()
    {
        const uint side = 300;
        var panel = new Panel();
        using var producer = new HostMemorySurfaceProducer(panel, Format, Width, Height);
        using var drawn = CreateTarget(_game, Width, Height);
        using var larger = CreateTarget(_game, side, side);
        ProducePicture(producer, drawn, MakePicture(Width, Height));
        var first = panel.Bound;
        using var taken = SharedSurface.Import(_panel, first);
        Show(taken);

        var picture = MakePicture(side, side);
        ProducePicture(producer, larger, picture);
        using var largerTaken = SharedSurface.Import(_panel, panel.Bound);
        Show(largerTaken);

        Assert.That(panel.Bound.MemoryPath, Is.Not.EqualTo(first.MemoryPath));
        Assert.That(ReadCopy(largerTaken), Is.EqualTo(picture));
        AssertNoneLost();
    }

    // Where a device takes no memory of the process, on either side.
    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void AFrame_ComesTexelForTexel_WithTheSlotsInPlaceOrThroughACopy(bool gameImports, bool panelImports)
    {
        var panel = new Panel();
        using var producer = new HostMemorySurfaceProducer(panel, Format, Width, Height, 3, gameImports);
        using var drawn = CreateTarget(_game, Width, Height);
        using var copy = CreateTarget(_panel, Width, Height);
        var picture = MakePicture(Width, Height);
        ProducePicture(producer, drawn, picture);

        using var import = new HostFrameImport(_panel, new ImportedFrameRings(), panel.Bound, panelImports);
        Assert.That(import.ImportsSlots, Is.EqualTo(panelImports));
        Draw(_panel, _shown, () => Assert.That(import.CopyNewestInto(_panel, copy), Is.Not.Zero), DoNothing);
        _panel.DeviceWaitIdle();

        Assert.That(ReadTexels(copy), Is.EqualTo(picture));
        AssertNoneLost();
    }

    [Test]
    public void TheMemoryOfARing_IsWrittenInPlace()
    {
        using var ring = new HostFrameRing(_game, Width * Height * 4, Format, 3);

        Assert.That(ring.ImportsSlots, Is.True);
    }

    // As where something throws between a frame and its Submit: the copy never reaches the card.
    [Test]
    public void AFrameBrokenOffWithItsCopy_DoesNotStopTheOnesAfterIt()
    {
        var panel = new Panel();
        using var producer = new HostMemorySurfaceProducer(panel, Format, Width, Height);
        using var drawn = CreateTarget(_game, Width, Height);
        using var halfDrawn = CreateTarget(_game, Width / 2, Height / 2);
        var picture = MakePicture(Width, Height);
        var halfPicture = MakePicture(Width / 2, Height / 2);

        BreakOff(producer, drawn);
        ProduceUntilShown(drawn, picture);
        BreakOff(producer, halfDrawn);
        ProduceUntilShown(halfDrawn, halfPicture);
        AssertNoneLost();

        void ProduceUntilShown(RenderTarget target, byte[] expected)
        {
            for (var frame = 0; frame < 2 * _game.MaxFramesInFlight; frame++)
            {
                ProducePicture(producer, target, expected);
            }

            Assert.That(panel.Bound?.Width, Is.EqualTo(target.Width));
            using var taken = SharedSurface.Import(_panel, panel.Bound);
            Show(taken);
            Assert.That(ReadCopy(taken), Is.EqualTo(expected));
        }
    }

    [Test]
    public void ADeviceOfAnotherCard_IsRefused_OnEitherSide()
    {
        var panel = new Panel();
        using var producer = new HostMemorySurfaceProducer(panel, Format, Width, Height);
        using var drawn = CreateTarget(_game, Width, Height);
        ProducePicture(producer, drawn, MakePicture(Width, Height));
        using var taken = SharedSurface.Import(_panel, panel.Bound);

        Draw(_panel, _shown, null, () => Assert.Throws<ArgumentException>(
            () => producer.Produce(_panel, _shown, Width, Height, false)));
        Draw(_game, drawn, () => Assert.Throws<ArgumentException>(() => taken.CopyNewestFrame(_game)), DoNothing);
        _panel.DeviceWaitIdle();
        _game.DeviceWaitIdle();
        AssertNoneLost();
    }

    // As when a window of the game closes and another shows its output: the ring goes on.
    [Test]
    public void TheDeviceThatStartedTheRingGone_AnotherOfItsCardGoesOn()
    {
        var panel = new Panel();
        using var producer = new HostMemorySurfaceProducer(panel, Format, Width, Height);
        var picture = MakePicture(Width, Height);
        using (var drawn = CreateTarget(_game, Width, Height))
        {
            ProducePicture(producer, drawn, MakePicture(Width, Height));
        }

        _gameCard.WaitIdle();
        _gameCard.RemoveDevice(_game);
        _game = _gameCard.CreateRenderDevice();
        using var drawnAfter = CreateTarget(_game, Width, Height);
        ProducePicture(producer, drawnAfter, picture);

        using var taken = SharedSurface.Import(_panel, panel.Bound);
        Show(taken);
        Assert.That(ReadCopy(taken), Is.EqualTo(picture));
        AssertNoneLost();
    }

    // Each frame is of one color, its number: one written over while it is copied is of two.
    [Test]
    public void FramesMadeWhileThePanelDraws_AreShownWhole_AndInOrder()
    {
        const uint side = 1024;
        const int wanted = 40;
        var panel = new Panel();
        using var producer = new HostMemorySurfaceProducer(panel, Format, side, side);
        using var drawn = CreateTarget(_game, side, side);
        MakeUntilBound();
        using var taken = SharedSurface.Import(_panel, panel.Bound);

        using var enough = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var game = Task.Run(() =>
        {
            for (var frame = 100; !enough.IsCancellationRequested; frame++)
            {
                Make(frame);
            }
        });

        var shown = new List<uint>();
        try
        {
            while (shown.Distinct().Count() < wanted && !game.IsCompleted)
            {
                Show(taken);
                if (taken.FrameCopy == null)
                {
                    continue;
                }

                var texels = MemoryMarshal.Cast<byte, uint>(ReadCopy(taken));
                Assert.That(texels.IndexOfAnyExcept(texels[0]), Is.EqualTo(-1), $"frame {texels[0]:x} is whole");
                shown.Add(texels[0] & 0xffffff);
            }
        }
        finally
        {
            enough.Cancel();
            game.GetAwaiter().GetResult();
        }

        Assert.That(shown.Distinct().Count(), Is.EqualTo(wanted));
        Assert.That(shown, Is.Ordered);
        AssertNoneLost();

        void MakeUntilBound()
        {
            for (var frame = 1; panel.Bound == null; frame++)
            {
                Make(frame);
                _game.DeviceWaitIdle();
                producer.NoteSubmitted();
            }
        }

        void Make(int frame)
        {
            _game.ClearColor = new Color((byte)frame, (byte)(frame >> 8), (byte)(frame >> 16), (byte)255);
            Draw(_game, drawn, null, () => producer.Produce(_game, drawn, side, side, false));
            producer.NoteSubmitted();
        }
    }

    // The memory is unmapped with its last surface, while the frames copied from it may still be on the card.
    [Test]
    public void SurfacesClosedRightAfterTheirFrames_LeaveBothCardsWell()
    {
        const uint side = 1024;
        var panel = new Panel();
        using var drawn = CreateTarget(_game, side, side);
        for (var round = 0; round < 20; round++)
        {
            using var producer = new HostMemorySurfaceProducer(panel, Format, side, side);
            _game.ClearColor = Colors.Lime;
            for (var frame = 0; frame < 3; frame++)
            {
                Draw(_game, drawn, null, () => producer.Produce(_game, drawn, side, side, false));
                _game.DeviceWaitIdle();
                producer.NoteSubmitted();
            }

            using var taken = SharedSurface.Import(_panel, panel.Bound);
            Draw(_panel, _shown, () => taken.CopyNewestFrame(_panel), DoNothing);
            Draw(_game, drawn, null, () => producer.Produce(_game, drawn, side, side, false));
        }

        _panelCard.WaitIdle();
        _gameCard.WaitIdle();
        AssertNoneLost();
    }

    [Test]
    public void MemoryNotOfWholePages_IsRefused_AndSoIsAPictureThatDoesNotFit()
    {
        var alignment = _game.SurfaceSharing.HostMemoryAlignment;
        Assert.That(alignment, Is.Not.Zero);

        using var drawn = CreateTarget(_game, Width, Height);
        using var small = Buffer.New(_game, 16, BufferUsageFlags.TransferDst, BufferMemoryUsage.ReadFromGpu);
        using var unread = Buffer.New(_game, Width * Height * 4, BufferUsageFlags.TransferSrc,
            BufferMemoryUsage.ReadFromGpu);
        using var enough = Buffer.New(_game, Width * Height * 4, BufferUsageFlags.TransferDst,
            BufferMemoryUsage.ReadFromGpu);
        using var manySamples = RenderTarget.New(_game, Width, Height, MSAALevel.X4, PixelFormat.R8G8B8A8_UNORM);
        Assert.Throws<NotSupportedException>(() => Buffer.ImportHostMemory(_game, (nuint)alignment + 4, alignment,
            BufferUsageFlags.TransferDst));
        Assert.Throws<NotSupportedException>(() => Buffer.ImportHostMemory(_game, (nuint)alignment, alignment + 4,
            BufferUsageFlags.TransferDst));
        Draw(_game, drawn, null, () =>
        {
            Assert.Throws<ArgumentException>(() => _game.CopyIntoBuffer(drawn, small, Width, Height));
            Assert.Throws<ArgumentException>(() => _game.CopyIntoBuffer(drawn, unread, Width, Height));
            Assert.Throws<ArgumentException>(() => _game.CopyIntoBuffer(manySamples, enough, Width, Height));
        });
        _game.DeviceWaitIdle();
        AssertNoneLost();
    }

    private static RenderTarget CreateTarget(IGraphicsDevice device, uint width, uint height) =>
        RenderTarget.New(device, width, height, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);

    /// <summary>A picture no two texels of which are the same, so that a row out of its place shows.</summary>
    private static byte[] MakePicture(uint width, uint height)
    {
        var picture = new byte[width * height * 4];
        for (var texel = 0; texel < width * height; texel++)
        {
            picture[texel * 4] = (byte)texel;
            picture[texel * 4 + 1] = (byte)(texel >> 8);
            picture[texel * 4 + 2] = (byte)(texel >> 16);
            picture[texel * 4 + 3] = 255;
        }

        return picture;
    }

    private static byte[] ReadCopy(SharedSurface taken) => ReadTexels((Texture)taken.FrameCopy);

    private static byte[] ReadTexels(Texture texture)
    {
        using var image = texture.ToImage();
        var texels = new byte[texture.Width * texture.Height * 4];
        Marshal.Copy(image.DataPointer, texels, 0, texels.Length);
        return texels;
    }

    private static void Draw(IGraphicsDevice device, RenderTarget target, Action before, Action after)
    {
        device.SetRenderTargets(target);
        Assert.That(device.BeginDraw(beforeRenderPass: before), Is.True);
        device.EndDraw();
        after();
        device.Submit();
        device.FrameEnded();
    }

    private static void DoNothing()
    {
    }

    /// <summary>Has the producer give <paramref name="picture"/>; the first frame of a size or ring is taken twice, once
    /// to hand its memory over.</summary>
    private void ProducePicture(HostMemorySurfaceProducer producer, RenderTarget drawn, byte[] picture)
    {
        using var source = Texture.New(_game, new TextureDescription
        {
            Dimension = TextureDimension.Texture2D, Width = drawn.Width, Height = drawn.Height, Depth = 1,
            ArrayLayers = 1, MipLevels = 1, Format = Format, Samples = MSAALevel.None,
            ImageAspect = TextureAspects.Color,
            Usage = TextureUsage.Sampled | TextureUsage.CopySource | TextureUsage.CopyDestination
        });
        _game.UpdateTextureRegions(source,
            [new TextureRegionUpdate(0, 0, 0, 0, drawn.Width, drawn.Height, picture)]);
        var whole = new Rectangle<int>(0, 0, (int)drawn.Width, (int)drawn.Height);
        for (var frame = 0; frame < 2; frame++)
        {
            Draw(_game, drawn, null, () =>
            {
                _game.CopyRegion(source, whole, drawn, whole, TextureFilter.Nearest);
                _game.TransitionToBlend(drawn);
                producer.Produce(_game, drawn, drawn.Width, drawn.Height, false);
            });
            _game.DeviceWaitIdle();
            producer.NoteSubmitted();
        }
    }

    /// <summary>Records a frame with its copy and never submits it, though it is counted as ended.</summary>
    private void BreakOff(HostMemorySurfaceProducer producer, RenderTarget drawn)
    {
        _game.SetRenderTargets(drawn);
        Assert.That(_game.BeginDraw(), Is.True);
        _game.EndDraw();
        producer.Produce(_game, drawn, drawn.Width, drawn.Height, false);
        _game.FrameEnded();
    }

    private void Show(SharedSurface taken)
    {
        Draw(_panel, _shown, () => taken.CopyNewestFrame(_panel), DoNothing);
        _panel.DeviceWaitIdle();
    }

    private void AssertNoneLost()
    {
        Assert.That(_gameCard.IsLost, Is.False);
        Assert.That(_panelCard.IsLost, Is.False);
    }
}
