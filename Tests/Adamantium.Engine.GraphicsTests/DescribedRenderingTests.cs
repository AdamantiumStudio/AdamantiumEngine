using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Vulkan;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>
/// A rendering begun from a description, into a texture or a level of one, and a copy in the middle of a frame leave each
/// its own pixels, the frame goes on into what it was drawing into before, and none of it allocates once warm.
/// </summary>
[TestFixture]
public class DescribedRenderingTests
{
    private const int Size = 16;

    private IGraphicsDevice device;
    private GraphicsPresenter presenter;
    private Effect effect;
    private Adamantium.Graphics.Buffer green;
    private Adamantium.Graphics.Buffer white;

    [SetUp]
    public void StartDevice()
    {
        device = GpuFixture.CreateRenderDevice();
        effect = Effect.CompileFromFile(Path.Combine("EffectsData", "ClipFill.fx"), device);
        green = Cover(new Vector4F(0, 1, 0, 1));
        white = Cover(new Vector4F(1, 1, 1, 1));
        var parameters = new PresentationParameters(PresenterType.RenderTarget, Size, Size, IntPtr.Zero);
        presenter = device.CreatePresenter(parameters, "described_rendering");
        device.ClearColor = Colors.Black;
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.MSAALevel = presenter.MSAALevel;
        device.Presenter = presenter;
        device.CullMode = CullMode.None;
        device.ColorBlendEnabled = false;
    }

    [TearDown]
    public void ReleaseDevices()
    {
        green?.Dispose();
        white?.Dispose();
        presenter?.Dispose();
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void ANestedRendering_LeavesTheOuterOneAndTheFrameTheirOwn()
    {
        var outer = NewTarget("outer");
        var inner = NewTarget("inner");
        var originInside = default(NativePoint);
        var originAfter = new NativePoint(-1, -1);

        RunFrame(() =>
        {
            Begin(outer, LoadAction.Clear, Colors.Red);
            device.BeginRendering(new RenderingDescription
            {
                Colors = new ReadOnlySpan<IRenderTarget>(in inner),
                ColorLoad = LoadAction.Clear,
                ClearColor = Colors.Blue,
                TargetOrigin = new NativePoint(4, 4),
            });
            originInside = device.TargetOrigin;
            device.SetViewports(new Viewport<float>(4, 4, Size, Size, 0, 1));
            device.SetScissors(new Rectangle<int>(4, 4, Size, Size));
            Fill(green);
            device.EndRendering();
            device.EndRendering();
            originAfter = device.TargetOrigin;
            Fill(white);
        });

        Assert.Multiple(() =>
        {
            Assert.That(originInside, Is.EqualTo(new NativePoint(4, 4)), "the inner at its origin");
            Assert.That(originAfter, Is.EqualTo(new NativePoint(0, 0)), "the frame's origin given back");
            Assert.That(PixelAt(outer, 0, 3, 3), Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "the outer cleared red, BGRA");
            Assert.That(PixelAt(inner, 0, 3, 3), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the inner drawn green");
            Assert.That(PixelAt(presenter.RenderTarget.ResolveTexture, 0, 3, 3), Is.EqualTo(new byte[] { 255, 255, 255, 255 }),
                "the frame drawn after both");
        });
        outer.Dispose();
        inner.Dispose();
    }

    [Test]
    public void AFrameBrokenOffInsideARendering_LeavesTheNextOneDrawingIntoTheFrame()
    {
        var inner = NewTarget("broken_off");
        Assert.That(device.BeginDraw(), Is.True);
        Begin(inner, LoadAction.Clear, Colors.Red);

        RunFrame(() => Fill(white));

        Assert.That(PixelAt(presenter.RenderTarget.ResolveTexture, 0, 3, 3), Is.EqualTo(new byte[] { 255, 255, 255, 255 }));
        inner.Dispose();
    }

    [Test]
    public void ARenderingThatLoads_DrawsOverWhatTheOneBeforeLeft()
    {
        var target = NewTarget("over");
        var frameScissor = default(Rectangle<int>);

        RunFrame(() =>
        {
            Begin(target, LoadAction.Clear, Colors.Red);
            device.EndRendering();
            Begin(target, LoadAction.Load, default);
            device.SetScissors(new Rectangle<int>(0, 0, Size / 2, Size));
            Fill(green);
            device.EndRendering();
            frameScissor = device.CurrentScissors[0];
        });

        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(target, 0, 2, 3), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "drawn over");
            Assert.That(PixelAt(target, 0, Size - 2, 3), Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "left red");
            Assert.That(frameScissor, Is.EqualTo(new Rectangle<int>(0, 0, Size, Size)), "the frame's scissor given back");
        });
        target.Dispose();
    }

    [Test]
    public void ARenderingInsideALevel_GoesBackToTheLevel()
    {
        var levels = Texture.New(device, Description(TextureUsage.Sampled | TextureUsage.ColorTarget | TextureUsage.CopySource, 2),
            "levels");
        var inside = NewTarget("inside");

        RunFrame(() =>
        {
            device.BeginRendering(new RenderingDescription { Texture = levels, Level = 1, ColorLoad = LoadAction.DontCare });
            device.SetViewports(new Viewport<float>(0, 0, Size / 2, Size / 2, 0, 1));
            device.SetScissors(new Rectangle<int>(0, 0, Size / 2, Size / 2));
            Begin(inside, LoadAction.Clear, Colors.Red);
            device.EndRendering();
            Fill(green);
            device.EndRendering();
        });

        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(levels, 1, 2, 2), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the level drawn green");
            Assert.That(PixelAt(inside, 0, 2, 2), Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "the inner cleared red");
            Assert.That(PixelAt(presenter.RenderTarget.ResolveTexture, 0, 2, 2), Is.EqualTo(new byte[] { 0, 0, 0, 255 }),
                "the frame not drawn over");
        });
        levels.Dispose();
        inside.Dispose();
    }

    [Test]
    public void ACopyOfTheFrame_LandsScaledAndTheFrameGoesOn()
    {
        var copy = Texture.New(device, Description(TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.CopySource, 1),
            "copy");

        RunFrame(() =>
        {
            device.SetScissors(new Rectangle<int>(0, 0, Size / 2, Size / 2));
            Fill(green);
            device.CopyRegion(presenter.RenderTarget, new Rectangle<int>(0, 0, Size / 2, Size / 2), copy,
                new Rectangle<int>(0, 0, Size, Size), TextureFilter.Nearest);
            device.SetScissors(new Rectangle<int>(Size / 2, 0, Size / 2, Size));
            Fill(white);
        });

        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(copy, 0, Size - 2, Size - 2), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the quarter, scaled up");
            Assert.That(PixelAt(presenter.RenderTarget.ResolveTexture, 0, 2, 2), Is.EqualTo(new byte[] { 0, 255, 0, 255 }),
                "the frame still has its pixels after the copy");
            Assert.That(PixelAt(presenter.RenderTarget.ResolveTexture, 0, Size - 2, 2),
                Is.EqualTo(new byte[] { 255, 255, 255, 255 }), "and drew on after it");
        });
        copy.Dispose();
    }

    [Test]
    public void FillingTheLevelsOfATextureOfOne_DoesNothing()
    {
        var single = Texture.New(device, Description(TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.CopySource, 1),
            "single");

        RunFrame(() => device.FillMipmaps(single));

        Assert.That(single.Layout, Is.EqualTo(TextureLayout.ShaderRead));
        single.Dispose();
    }

    [Test]
    public void RenderingsAndCopies_AllocateNothingOnceWarm()
    {
        var outer = NewTarget("outer");
        var inner = NewTarget("inner");
        var levels = Texture.New(device, Description(TextureUsage.Sampled | TextureUsage.ColorTarget | TextureUsage.CopySource
                                                     | TextureUsage.CopyDestination, 2), "levels");
        var copy = Texture.New(device, Description(TextureUsage.Sampled | TextureUsage.CopyDestination | TextureUsage.CopySource, 1),
            "copy");
        var allocated = new long[4];

        for (var frame = 0; frame < allocated.Length; frame++)
        {
            var index = frame;
            RunFrame(() =>
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                Begin(outer, LoadAction.Clear, Colors.Red);
                Begin(inner, LoadAction.Clear, Colors.Blue);
                device.EndRendering();
                device.EndRendering();
                device.BeginRendering(new RenderingDescription { Texture = levels, Level = 1, ColorLoad = LoadAction.DontCare });
                device.EndRendering();
                device.CopyRegion(presenter.RenderTarget, new Rectangle<int>(0, 0, Size, Size), copy,
                    new Rectangle<int>(0, 0, Size, Size), TextureFilter.Linear);
                device.FillMipmaps(levels);
                device.ResumeRendering();
                allocated[index] = GC.GetAllocatedBytesForCurrentThread() - before;
            });
        }

        TestContext.Out.WriteLine($"bytes a frame: {string.Join(", ", allocated)}");
        Assert.That(allocated.Skip(2), Is.All.Zero, $"bytes a frame: {string.Join(", ", allocated)}");
        outer.Dispose();
        inner.Dispose();
        levels.Dispose();
        copy.Dispose();
    }

    private void Begin(IRenderTarget target, LoadAction load, Color clear) =>
        device.BeginRendering(new RenderingDescription
        {
            Colors = new ReadOnlySpan<IRenderTarget>(in target),
            ColorLoad = load,
            ClearColor = clear,
        });

    private Adamantium.Graphics.Buffer Cover(Vector4F color)
    {
        ClipVertex[] corners =
        [
            new() { Position = new Vector2F(-1, -1), Color = color },
            new() { Position = new Vector2F(3, -1), Color = color },
            new() { Position = new Vector2F(-1, 3), Color = color },
        ];
        return Adamantium.Graphics.Buffer.Vertex.New(device, corners);
    }

    private IRenderTarget NewTarget(string name) =>
        device.CreateRenderTarget(Size, Size, MSAALevel.None, presenter.RenderTarget.SurfaceFormat,
            TextureUsage.Sampled | TextureUsage.CopySource, TextureLayout.ShaderRead, name);

    private static TextureDescription Description(TextureUsage usage, uint levels) => new()
    {
        Width = Size,
        Height = Size,
        Depth = 1,
        ArrayLayers = 1,
        MipLevels = levels,
        Samples = MSAALevel.None,
        Format = PixelFormat.R8G8B8A8_UNORM,
        InitialLayout = TextureLayout.Undefined,
        DesiredImageLayout = TextureLayout.ShaderRead,
        ImageAspect = TextureAspects.Color,
        ImageTiling = TextureTiling.Optimal,
        Usage = usage,
        Dimension = Adamantium.Imaging.TextureDimension.Texture2D,
    };

    private void Fill(Adamantium.Graphics.Buffer cover)
    {
        device.VertexType = typeof(ClipVertex);
        device.PrimitiveTopology = PrimitiveType.TriangleList;
        effect.Techniques[0].Passes[0].Apply();
        device.Draw(cover, 3);
    }

    private void RunFrame(Action draw)
    {
        var before = VulkanInstance.RecentValidationMessages.ToArray();
        Assert.That(device.BeginDraw(), Is.True);
        device.SetViewports(new Viewport<float>(0, 0, Size, Size, 0, 1));
        device.SetScissors(new Rectangle<int>(0, 0, Size, Size));
        draw();
        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        device.DeviceWaitIdle();
        Assert.That(VulkanInstance.RecentValidationMessages.Except(before), Is.Empty, "no validation error");
    }

    private static byte[] PixelAt(ITexture texture, uint level, int x, int y)
    {
        using var image = texture.ToImage(0, level);
        var width = Math.Max(1, Size >> (int)level);
        var pixel = new byte[4];
        Marshal.Copy(image.DataPointer + (y * width + x) * 4, pixel, 0, 4);
        return pixel;
    }
}
