using System;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Particles;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Particles emitted, moved and killed on the card, drawn through an identity camera into a target of 100 by 100:
/// x of -1 is its left edge, 1 its right, the center at 50, 50.</summary>
[TestFixture]
public class ParticleSystemTests
{
    private const int Size = 100;
    private const float Step = 0.1f;

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void ParticlesEmitted_AreDrawnWhereTheEmitterIs()
    {
        var settings = new ParticleTestSettings();

        var pixels = Run(settings, steps: 3, emitterX: _ => 0.5f);

        Assert.Multiple(() =>
        {
            Assert.That(Brightness(pixels, 75, 50), Is.GreaterThan(0.9f), "at the emitter");
            Assert.That(Brightness(pixels, 25, 50), Is.LessThan(0.05f), "away from it");
        });
    }

    [Test]
    public void ARateOfNothing_EmitsNothing()
    {
        var settings = new ParticleTestSettings { Rate = 0 };

        var pixels = Run(settings, steps: 3, emitterX: _ => 0f);

        Assert.That(Brightness(pixels, 50, 50), Is.LessThan(0.05f));
    }

    [Test]
    public void Particles_DieWhenTheirLifeIsOver()
    {
        var settings = new ParticleTestSettings { LifeMin = 0.25f, LifeMax = 0.25f };

        var pixels = Run(settings, steps: 8, emitterX: _ => 0f, rateFromStep: (step, rate) => step < 2 ? rate : 0);

        Assert.That(Brightness(pixels, 50, 50), Is.LessThan(0.05f));
    }

    // Emitted in the first step only, moving right at a meter a second: half a second on they are half a meter away.
    [Test]
    public void Particles_MoveAtTheirSpeed()
    {
        var settings = new ParticleTestSettings { Rate = 10 / Step, SpeedMin = 1, SpeedMax = 1 };

        var pixels = Run(settings, steps: 5, emitterX: _ => 0f, rateFromStep: (step, rate) => step < 1 ? rate : 0);

        Assert.Multiple(() =>
        {
            Assert.That(Brightness(pixels, 75, 50), Is.GreaterThan(0.9f), "half a meter on");
            Assert.That(Brightness(pixels, 50, 50), Is.LessThan(0.05f), "where they started");
        });
    }

    // Emitted at the center, the emitter then moved half a meter right: in the world they stay, with it they go along.
    [TestCase(ParticleSpace.World, 50, 75)]
    [TestCase(ParticleSpace.Emitter, 75, 50)]
    public void AnEmitterMoved_TakesItsParticlesAlong_OnlyWhenTheyMoveWithIt(ParticleSpace space, int lit, int dark)
    {
        var settings = new ParticleTestSettings { Space = space };

        var pixels = Run(settings, steps: 4, emitterX: step => step < 2 ? 0f : 0.5f,
            rateFromStep: (step, rate) => step < 2 ? rate : 0);

        Assert.Multiple(() =>
        {
            Assert.That(Brightness(pixels, lit, 50), Is.GreaterThan(0.9f), "where they are");
            Assert.That(Brightness(pixels, dark, 50), Is.LessThan(0.05f), "where they are not");
        });
    }

    [Test]
    public void ABurst_EmitsWithNoRate()
    {
        var settings = new ParticleTestSettings { Rate = 0 };

        var pixels = Run(settings, steps: 2, emitterX: _ => 0f,
            beforeStep: (step, particles) => { if (step == 0) particles.Burst(20); });

        Assert.That(Brightness(pixels, 50, 50), Is.GreaterThan(0.9f));
    }

    // Asked for before the second step, living a quarter of a second: quiet again only once that life is over.
    [Test]
    public void ASystem_IsQuiet_OnlyOnceItsLastBurstHasDied()
    {
        var settings = new ParticleTestSettings { Rate = 0, LifeMin = 0.25f, LifeMax = 0.25f };
        var quiet = new bool[6];

        Run(settings, steps: 6, emitterX: _ => 0f, beforeStep: (step, particles) =>
        {
            quiet[step] = particles.IsQuiet;
            if (step == 1)
            {
                particles.Burst(5);
            }
        });

        Assert.That(quiet, Is.EqualTo(new[] { true, true, false, false, false, true }));
    }

    // Spread all round, but flat: none moves toward the camera, so all go a meter a second across in half a second.
    [Test]
    public void FlatParticles_MoveOnlyAcross()
    {
        var settings = new ParticleTestSettings
        {
            Rate = 400 / Step, SpeedMin = 1, SpeedMax = 1, Spread = 180, IsFlat = true, Direction = new Vector3F(1, 0, 0),
        };

        var pixels = Run(settings, steps: 5, emitterX: _ => 0f, rateFromStep: (step, rate) => step < 1 ? rate : 0);

        Assert.Multiple(() =>
        {
            Assert.That(Brightness(pixels, 50, 50), Is.LessThan(0.05f), "none left near where they started");
            Assert.That(Brightness(pixels, 75, 50) + Brightness(pixels, 25, 50) + Brightness(pixels, 50, 25) +
                Brightness(pixels, 50, 75), Is.GreaterThan(0.5f), "on the ring half a meter round");
        });
    }

    private static byte[] Run(ParticleTestSettings settings, int steps, Func<int, float> emitterX,
        Func<int, float, float> rateFromStep = null, Action<int, IParticleSystem> beforeStep = null)
    {
        var device = GpuFixture.CreateRenderDevice();
        var presentation = new PresentationParameters(PresenterType.RenderTarget, Size, Size, IntPtr.Zero);
        using var presenter = GraphicsPresenter.Create(device, presentation, "particles");
        using var particles = IParticleSystem.Create(device, settings);
        var target = (Texture)presenter.RenderTarget.ResolveTexture;
        var rate = settings.Rate;
        device.ClearColor = Colors.Black;
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.MSAALevel = presenter.MSAALevel;
        device.Presenter = presenter;

        for (var step = 0; step < steps; step++)
        {
            settings.Rate = rateFromStep?.Invoke(step, rate) ?? rate;
            beforeStep?.Invoke(step, particles);
            var emitter = Matrix4x4.CreateTranslation<float>(emitterX(step), 0, 0.5f);
            Assert.That(device.BeginDraw(beforeRenderPass: _ => particles.Step(Step, emitter)), Is.True);
            device.SetViewports(new Viewport { Width = Size, Height = Size, MinDepth = 0, MaxDepth = 1 });
            device.SetScissors(new Rect2D { Extent = new Extent2D { Width = Size, Height = Size } });
            device.DepthCompareFunction = CompareOp.Always;
            particles.Draw(Matrix4x4F.Identity, Matrix4x4F.Identity, Matrix4x4F.Identity);
            device.EndDraw();
            device.Submit();
            presenter.Present();
            device.FrameEnded();
        }

        device.DeviceWaitIdle();
        using var image = target.ToImage();
        var pixels = new byte[Size * Size * 4];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        return pixels;
    }

    private static float Brightness(byte[] pixels, int x, int y)
    {
        var at = (y * Size + x) * 4;
        return (pixels[at] + pixels[at + 1] + pixels[at + 2]) / (3 * 255f);
    }
}
