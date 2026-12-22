using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.MetalTests;

/// <summary>Frames one device makes and another shows, as a game's and its panel's do.</summary>
[TestFixture]
public class SharedSurfaceTests
{
    private const uint Size = 16;

    private static readonly SurfaceFormat Format = SurfaceFormat.R8G8B8A8.UNorm;

    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _game;
    private IGraphicsDevice _panel;
    private RenderTarget _drawn;
    private RenderTarget _shown;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _game = _metal.CreateRenderDevice();
        _panel = _metal.CreateRenderDevice();
        _drawn = RenderTarget.New(_game, Size, Size, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
        _shown = RenderTarget.New(_panel, Size, Size, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
    }

    [TearDown]
    public void CloseCard() => _metal?.Dispose();

    [Test]
    public void FramesOfTheGame_ReachThePanel_AndTheSurfacesComeBack()
    {
        var panel = new Panel();
        using var producer = new SharedSurfaceProducer(panel, Format);
        var colors = new[] { Colors.Red, Colors.Lime, Colors.Blue, Colors.White, Colors.Yellow, Colors.Cyan };
        foreach (var color in colors)
        {
            Produce(producer, color);
        }

        using (var taken = SharedSurface.Import(_panel, panel.Bound))
        {
            Show(taken);
            Assert.That(ReadCopy(taken), Is.EqualTo(Colors.Blue), "the third fills the ring, and none is given back");

            foreach (var color in colors)
            {
                Produce(producer, color);
                Assert.That(producer.WaitUntilShown(TimeSpan.FromSeconds(1)), Is.True);
                Show(taken);
                Assert.That(ReadCopy(taken), Is.EqualTo(color));
            }
        }

        Assert.That(_metal.IsLost, Is.False);
    }

    // Each frame is of one gray, brighter than the last: one written over while it is copied is of two.
    [Test]
    public void FramesMadeWhileThePanelDraws_AreShownWhole_AndInOrder()
    {
        const uint side = 2048;
        const int frames = 250;
        var panel = new Panel();
        using var producer = new SharedSurfaceProducer(panel, Format);
        using var drawn = RenderTarget.New(_game, side, side, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
        for (var frame = 1; frame <= 2; frame++)
        {
            Make(frame);
            _game.DeviceWaitIdle();
        }

        using var taken = SharedSurface.Import(_panel, panel.Bound);
        var game = Task.Run(() =>
        {
            for (var frame = 3; frame <= frames; frame++)
            {
                producer.WaitUntilShown(TimeSpan.FromSeconds(1));
                Make(frame);
            }
        });

        var shown = new List<int>();
        while (shown.Count == 0 || !game.IsCompleted)
        {
            Draw(_panel, _shown, () => taken.CopyNewestFrame(_panel), () => { });
            using var image = ((Texture)taken.FrameCopy).ToImage();
            var texels = MemoryMarshal.Cast<byte, uint>(Copy(image, side));
            Assert.That(texels.IndexOfAnyExcept(texels[0]), Is.EqualTo(-1), $"frame {texels[0]:x} is whole");
            shown.Add((int)(texels[0] & 0xff));
        }

        game.GetAwaiter().GetResult();
        Assert.That(shown, Is.Ordered);
        Assert.That(shown.Distinct().Count(), Is.GreaterThan(10));
        Assert.That(_metal.IsLost, Is.False);

        void Make(int frame)
        {
            _game.ClearColor = new Color((byte)frame, (byte)frame, (byte)frame, (byte)255);
            Draw(_game, drawn, null, () => producer.Produce(_game, drawn, side, side, true));
            producer.NoteSubmitted();
        }
    }

    [Test]
    public void AFrameNotShown_IsNotWaitedForLongerThanAsked()
    {
        using var surface = SharedSurface.CreateInDevice(_game, Size, Size, Format);
        surface.WriteRegions(_game, [Fill(Colors.Red)], 1);
        _game.DeviceWaitIdle();

        Assert.That(surface.WaitConsumed(1, TimeSpan.FromMilliseconds(20)), Is.False);
        Assert.That(surface.WaitConsumed(0, TimeSpan.Zero), Is.True);
    }

    [Test]
    public void WhatWasTaken_LastsPastTheDeviceThatMadeIt()
    {
        var surface = SharedSurface.CreateInDevice(_game, Size, Size, Format);
        using var taken = SharedSurface.Import(_panel, surface.Descriptor);
        surface.WriteRegions(_game, [Fill(Colors.Lime)], 1);

        surface.Dispose();
        _metal.RemoveDevice(_game);
        _metal.WaitIdle();
        Show(taken);

        Assert.That(ReadCopy(taken), Is.EqualTo(Colors.Lime));
        Assert.That(_metal.IsLost, Is.False);
    }

    [Test]
    public void ASurface_IsWrittenOnlyByItsProducer_WithNewerFrames_OnceGivenBack()
    {
        using var surface = SharedSurface.CreateInDevice(_game, Size, Size, Format);
        using var taken = SharedSurface.Import(_panel, surface.Descriptor);

        Assert.That(surface.WriteRegions(_game, [], 1), Is.False);
        Assert.Throws<InvalidOperationException>(() => taken.WriteRegions(_panel, [Fill(Colors.Red)], 1));
        surface.WriteRegions(_game, [Fill(Colors.Red)], 1);
        _game.DeviceWaitIdle();
        Assert.Throws<ArgumentOutOfRangeException>(() => surface.WriteRegions(_game, [Fill(Colors.Red)], 1));
        Assert.Throws<InvalidOperationException>(() => surface.WriteRegions(_game, [Fill(Colors.Lime)], 2));

        Show(taken);
        Assert.That(surface.WriteRegions(_game, [Fill(Colors.Lime)], 2), Is.True);
        _game.DeviceWaitIdle();
        Show(taken);
        Assert.That(ReadCopy(taken), Is.EqualTo(Colors.Lime));
    }

    private static TextureRegionUpdate Fill(Color color) => new(0, 0, 0, 0, Size, Size,
        Enumerable.Repeat(new[] { color.R, color.G, color.B, color.A }, (int)(Size * Size)).SelectMany(texel => texel)
            .ToArray());

    private static byte[] Copy(Image image, uint side)
    {
        var texels = new byte[side * side * 4];
        Marshal.Copy(image.DataPointer, texels, 0, texels.Length);
        return texels;
    }

    private static Color ReadCopy(SharedSurface taken)
    {
        using var image = ((Texture)taken.FrameCopy).ToImage();
        return TextureTests.ReadPixel(image);
    }

    private void Produce(SharedSurfaceProducer producer, Color color)
    {
        _game.ClearColor = color;
        Draw(_game, _drawn, null, () => producer.Produce(_game, _drawn, Size, Size, true));
        producer.NoteSubmitted();
        _game.DeviceWaitIdle();
    }

    private void Show(SharedSurface taken)
    {
        Draw(_panel, _shown, () => taken.CopyNewestFrame(_panel), () => { });
        _panel.DeviceWaitIdle();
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
}
