using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>The levels of a texture drawn one after another, down to the smallest, stay as they were drawn: on AMD's
/// cards drawing into a small level put a square of 8 by 8 of nothing into another.</summary>
[TestFixture]
public class DrawnLevelsTests
{
    private const int Width = 384;
    private const int Height = 576;
    private const uint Levels = 7;
    private const int Textures = 40;

    private IGraphicsDevice device;
    private GraphicsPresenter presenter;
    private Effect effect;
    private Adamantium.Graphics.Buffer cover;

    [SetUp]
    public void StartDevice()
    {
        device = GpuFixture.CreateRenderDevice();
        effect = Effect.CompileFromFile(Path.Combine("EffectsData", "ClipFill.fx"), device);
        var color = new Vector4F(0.92f, 0.92f, 0.92f, 1);
        cover = Adamantium.Graphics.Buffer.Vertex.New(device, new ClipVertex[]
        {
            new() { Position = new Vector2F(-1, -1), Color = color },
            new() { Position = new Vector2F(3, -1), Color = color },
            new() { Position = new Vector2F(-1, 3), Color = color },
        });
        presenter = device.CreatePresenter(new PresentationParameters(PresenterType.RenderTarget, 16, 16, IntPtr.Zero),
            "drawn_levels");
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
        cover?.Dispose();
        presenter?.Dispose();
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void EveryLevel_StaysAsItWasDrawn()
    {
        var textures = Enumerable.Range(0, Textures).Select(_ => NewTexture()).ToArray();

        foreach (var texture in textures) DrawLevels(texture);

        var spoiled = textures.SelectMany((texture, at) => Enumerable.Range(0, (int)Levels)
            .Select(level => $"texture {at}, level {level}: {CountOtherPixels(texture, (uint)level)}"))
            .Where(told => !told.EndsWith(": 0")).ToArray();
        foreach (var texture in textures) texture.Dispose();
        Assert.That(spoiled, Is.Empty);
    }

    private ITexture NewTexture() => Texture.New(device, new TextureDescription
    {
        Width = Width,
        Height = Height,
        Depth = 1,
        ArrayLayers = 1,
        MipLevels = Levels,
        Samples = MSAALevel.None,
        Format = PixelFormat.R8G8B8A8_UNORM,
        InitialLayout = TextureLayout.Undefined,
        DesiredImageLayout = TextureLayout.ShaderRead,
        ImageAspect = TextureAspects.Color,
        ImageTiling = TextureTiling.Optimal,
        Usage = TextureUsage.Sampled | TextureUsage.ColorTarget | TextureUsage.CopySource | TextureUsage.CopyDestination,
        Dimension = Adamantium.Imaging.TextureDimension.Texture2D,
    }, "levels");

    private void DrawLevels(ITexture texture)
    {
        Assert.That(device.BeginDraw(), Is.True);
        for (var level = 0u; level < Levels; level++)
        {
            var (width, height) = (Width >> (int)level, Height >> (int)level);
            device.BeginRendering(new RenderingDescription
            {
                Texture = texture, Level = level, ColorLoad = LoadAction.DontCare
            });
            device.SetViewports(new Viewport<float>(0, 0, width, height, 0, 1));
            device.SetScissors(new Rectangle<int>(0, 0, width, height));
            device.VertexType = typeof(ClipVertex);
            device.PrimitiveTopology = PrimitiveType.TriangleList;
            effect.Techniques[0].Passes[0].Apply();
            device.Draw(cover, 3);
            device.EndRendering();
        }

        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
    }

    private static int CountOtherPixels(ITexture texture, uint level)
    {
        using var image = texture.ToImage(0, level);
        var pixels = new int[(Width >> (int)level) * (Height >> (int)level)];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        return pixels.Count(pixel => pixel != pixels[^1]);
    }
}
