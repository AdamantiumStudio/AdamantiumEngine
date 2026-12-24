using System.Diagnostics;
using Adamantium.Graphics.Core;
using NUnit.Framework;

namespace Adamantium.Engine.MetalTests;

/// <summary>How a denoiser, made aside for seconds, comes and goes; what it clears, the views drawn by rays show.
/// </summary>
[TestFixture]
public class DenoiserTests
{
    private static readonly DenoiserDescription Half = new()
    {
        InputWidth = 128, InputHeight = 72, OutputWidth = 256, OutputHeight = 144
    };

    private IMainGraphicsDevice _card;
    private IGraphicsDevice _device;

    [SetUp]
    public void OpenCard()
    {
        _card = Cards.OpenMetal();
        if (!_card.GraphicsAdapter.SupportsDenoising)
        {
            Assert.Ignore("This graphics card has no denoiser");
        }

        _device = _card.ResourceLoaderDevice;
    }

    [TearDown]
    public void CloseCard() => _card?.Dispose();

    [Test]
    public void ADenoiser_IsMadeAside_AndTellsWhen()
    {
        var called = Stopwatch.StartNew();
        using var denoiser = Denoiser.New(_device, Half);
        var waited = called.Elapsed;

        while (!denoiser.IsReady && called.Elapsed.TotalSeconds < 30)
        {
            Thread.Sleep(5);
        }

        Assert.That(denoiser.IsReady);
        Assert.That(waited, Is.LessThan(called.Elapsed / 2), "the frame waits for it");
    }

    // The device goes right after, and waits for what is still being made.
    [Test]
    public void ADenoiser_LetGoOf_BeforeItIsMade_GoesWithTheDevice()
    {
        Denoiser.New(_device, Half with { OutputWidth = 250 }).Dispose();
    }

    [Test]
    public void ADenoiser_NotMadeYet_Refuses()
    {
        using var denoiser = Denoiser.New(_device, Half with { OutputHeight = 142 });
        if (denoiser.IsReady)
        {
            Assert.Ignore("It was made at once");
        }

        Assert.That(() => denoiser.Denoise(default, null), Throws.InvalidOperationException);
    }
}
