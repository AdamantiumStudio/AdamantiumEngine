using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>
/// Drawing into a texture, a level of one or a copy in the middle of a frame leaves each its own pixels, and the frame
/// goes on into what it was drawing into before.
/// </summary>
[TestFixture]
public class DrawingIntoTests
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
        presenter = GraphicsPresenter.Create(device, parameters, "drawing_into");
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
    public void ANestedDrawing_LeavesTheOuterOneAndTheFrameTheirOwn()
    {
        var outer = NewTarget("outer");
        var inner = NewTarget("inner");

        RunFrame(() =>
        {
            device.BeginRenderingInto(outer, null, Colors.Red);
            device.BeginRenderingInto(inner, null, Colors.Blue);
            Fill(green);
            device.EndRenderingInto();
            device.EndRenderingInto();
            Fill(white);
        });

        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(outer, 0, 3, 3), Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "the outer cleared red, BGRA");
            Assert.That(PixelAt(inner, 0, 3, 3), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "the inner drawn green");
            Assert.That(PixelAt(presenter.RenderTarget.ResolveTexture, 0, 3, 3), Is.EqualTo(new byte[] { 255, 255, 255, 255 }),
                "the frame drawn after both");
        });
        outer.Dispose();
        inner.Dispose();
    }

    [Test]
    public void AFrameBrokenOffInsideADrawing_LeavesTheNextOneDrawingIntoTheFrame()
    {
        var inner = NewTarget("broken_off");
        Assert.That(device.BeginDraw(), Is.True);
        device.BeginRenderingInto(inner, null, Colors.Red);

        RunFrame(() => Fill(white));

        Assert.That(PixelAt(presenter.RenderTarget.ResolveTexture, 0, 3, 3), Is.EqualTo(new byte[] { 255, 255, 255, 255 }));
        inner.Dispose();
    }

    [Test]
    public void DrawingOverADrawing_KeepsWhatItLeft()
    {
        var target = NewTarget("over");

        RunFrame(() =>
        {
            device.BeginRenderingInto(target, null, Colors.Red);
            device.EndRenderingInto();
            device.BeginRenderingInto(target, null, null);
            device.SetScissors(new Rectangle<int>(0, 0, Size / 2, Size));
            Fill(green);
            device.EndRenderingInto();
        });

        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(target, 0, 2, 3), Is.EqualTo(new byte[] { 0, 255, 0, 255 }), "drawn over");
            Assert.That(PixelAt(target, 0, Size - 2, 3), Is.EqualTo(new byte[] { 0, 0, 255, 255 }), "left red");
            Assert.That(device.CurrentScissors[0].Width, Is.EqualTo(Size), "the frame's scissor back");
        });
        target.Dispose();
    }

    [Test]
    public void ADrawingInsideALevel_GoesBackToTheLevel()
    {
        var levels = Texture.New(device, Description(TextureUsage.Sampled | TextureUsage.ColorTarget | TextureUsage.CopySource, 2),
            "levels");
        var inside = NewTarget("inside");

        RunFrame(() =>
        {
            device.BeginRenderingInto(levels, 1);
            device.BeginRenderingInto(inside, null, Colors.Red);
            device.EndRenderingInto();
            Fill(green);
            device.EndRenderingInto();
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
                "the frame kept its pixels across the copy");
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
        Format = Format.R8G8B8A8_UNORM,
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
