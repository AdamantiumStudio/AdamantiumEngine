using System;
using System.Runtime.InteropServices;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A texture with a sampler (Slang <c>Sampler2D</c>) reads a Y'CbCr texture as RGB, turned by its conversion,
/// and any other as it is: one effect draws video frames of different conversions and a plain picture in one frame.
/// </summary>
[TestFixture]
public class TextureWithSamplerTests
{
    internal const int Cell = 16;

    private const string Shader = """
        Sampler2D Picture;

        [shader("vertex")]
        void FullVS(uint id : SV_VertexID, out float4 position : SV_Position, out float2 uv : TEXCOORD0)
        {
            uv = float2((id << 1) & 2, id & 2);
            position = float4(uv * 2 - 1, 0, 1);
        }

        [shader("fragment")]
        float4 PicturePS(float2 uv : TEXCOORD0) : SV_Target
        {
            return Picture.Sample(uv);
        }

        technique Pictures
        {
            pass Draw
            {
                VertexShader = FullVS;
                PixelShader = PicturePS;
            }
        }
        """;

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    // Red of BT.709 in television's range, green of BT.601 in all the values, blue as RGBA: each read as the color it is.
    [Test]
    public void VideoFramesOfTwoConversions_AndAPlainPicture_ReadAsTheirColors()
    {
        if (!GpuFixture.Main.GraphicsAdapter.SupportsYCbCrConversion)
        {
            Assert.Ignore("The GPU turns no Y'CbCr texture to RGB.");
        }

        var device = GpuFixture.CreateRenderDevice();
        using var red = Nv12(device, 63, 102, 240, new YCbCrConversion(Format.G8_B8R8_2PLANE_420_UNORM,
            YCbCrMatrix.Bt709, YCbCrRange.Limited));
        using var green = Nv12(device, 150, 43, 21, new YCbCrConversion(Format.G8_B8R8_2PLANE_420_UNORM,
            YCbCrMatrix.Bt601, YCbCrRange.Full));
        using var blue = Texture.CreateFrom(device, Description(2, 2, Format.R8G8B8A8_UNORM, null),
            [0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255]);

        using var image = DrawCells(device, red, green, blue);
        Assert.Multiple(() =>
        {
            Assert.That(EffectCompiler.Compile(Shader, "Pictures.fx").EffectData.Shaders.Exists(shader =>
                    shader.ResourceParameters.Exists(parameter => parameter.Type == EffectParameterType.TextureWithSampler)),
                "Sampler2D is a texture with a sampler");
            AssertColor(PixelOf(image, 3, 0), 255, 0, 0, "BT.709, television's range");
            AssertColor(PixelOf(image, 3, 1), 0, 255, 0, "BT.601, all the values");
            AssertColor(PixelOf(image, 3, 2), 0, 0, 255, "a plain picture, sampled linearly");
        });
    }

    /// <summary>Draws each of <paramref name="pictures"/> over a cell of <see cref="Cell"/> pixels, in a row, through a
    /// <c>Sampler2D</c>; the row as it came out, BGRA.</summary>
    internal static Adamantium.Imaging.Image DrawCells(IGraphicsDevice device, params ITexture[] pictures)
    {
        var width = (uint)(Cell * pictures.Length);
        using var effect = new Effect(device, EffectCompiler.Compile(Shader, "Pictures.fx").EffectData);
        using var presenter = GraphicsPresenter.Create(device,
            new PresentationParameters(PresenterType.RenderTarget, width, Cell, IntPtr.Zero), "texture_with_sampler");
        device.ClearColor = Colors.Black;
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.MSAALevel = presenter.MSAALevel;
        device.Presenter = presenter;
        device.CullMode = CullModeFlagBits.None;
        ((GraphicsDevice)device).ColorBlendEnabled = false;

        Assert.That(device.BeginDraw(), Is.True);
        device.SetScissors(new Rect2D { Extent = new Extent2D { Width = width, Height = Cell } });
        device.VertexType = null;
        device.PrimitiveTopology = PrimitiveTopology.TriangleList;
        for (var i = 0; i < pictures.Length; i++)
        {
            device.SetViewports(new Viewport { X = i * Cell, Width = Cell, Height = Cell, MinDepth = 0, MaxDepth = 1 });
            effect.Parameters["Picture"].SetResource(pictures[i]);
            effect.Techniques[0].Passes[0].Apply();
            device.Draw(3, 1);
        }

        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        device.DeviceWaitIdle();
        return ((Texture)presenter.RenderTarget.ResolveTexture).ToImage();
    }

    // A plain Texture2D reads no Y'CbCr texture: Vulkan samples one only through a sampler of its conversion.
    [Test]
    public void VideoFrame_OnAPlainTextureParameter_IsRefused()
    {
        if (!GpuFixture.Main.GraphicsAdapter.SupportsYCbCrConversion)
        {
            Assert.Ignore("The GPU turns no Y'CbCr texture to RGB.");
        }

        var plain = Shader
            .Replace("Sampler2D Picture;", "Texture2D Picture;\nSamplerState Linear;")
            .Replace("Picture.Sample(uv)", "Picture.Sample(Linear, uv)");
        var device = GpuFixture.CreateRenderDevice();
        var compiled = EffectCompiler.Compile(plain, "Plain.fx");
        Assert.That(compiled.EffectData, Is.Not.Null, string.Join("\n", compiled.Logger.Messages));
        using var effect = new Effect(device, compiled.EffectData);
        using var frame = Nv12(device, 63, 102, 240, new YCbCrConversion(Format.G8_B8R8_2PLANE_420_UNORM,
            YCbCrMatrix.Bt709, YCbCrRange.Limited));

        Assert.That(() => effect.Parameters["Picture"].SetResource(frame),
            Throws.TypeOf<NotSupportedException>().With.Message.Contains("Sampler2D"));
    }

    private static Texture Nv12(IGraphicsDevice device, byte y, byte cb, byte cr, YCbCrConversion conversion) =>
        Texture.CreateFrom(device, Description(Cell, Cell, Format.G8_B8R8_2PLANE_420_UNORM, conversion),
            Nv12Pixels(Cell, Cell, y, cb, cr));

    /// <summary>NV12 pixels of one color all over: Y' of every pixel, then CbCr of each 2 by 2.</summary>
    internal static byte[] Nv12Pixels(uint width, uint height, byte y, byte cb, byte cr)
    {
        var lumaBytes = (int)(width * height);
        var pixels = new byte[lumaBytes * 3 / 2];
        pixels.AsSpan(0, lumaBytes).Fill(y);
        for (var i = lumaBytes; i < pixels.Length; i += 2)
        {
            pixels[i] = cb;
            pixels[i + 1] = cr;
        }

        return pixels;
    }

    private static TextureDescription Description(uint width, uint height, Format format, YCbCrConversion conversion) => new()
    {
        Width = width,
        Height = height,
        Depth = 1,
        ArrayLayers = 1,
        MipLevels = 1,
        Samples = MSAALevel.None,
        Format = format,
        InitialLayout = ImageLayout.Undefined,
        DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal,
        ImageType = ImageType._2d,
        ImageAspect = ImageAspectFlagBits.ColorBit,
        ImageTiling = ImageTiling.Optimal,
        Usage = ImageUsageFlagBits.SampledBit | ImageUsageFlagBits.TransferDstBit,
        Dimension = TextureDimension.Texture2D,
        YCbCrConversion = conversion
    };

    /// <summary>BGRA of the middle of a cell of a row of <paramref name="cells"/>, drawn by <see cref="DrawCells"/>; or
    /// <paramref name="across"/> of the way across it and <paramref name="down"/> of the way down.</summary>
    internal static byte[] PixelOf(Adamantium.Imaging.Image image, int cells, int cell, double across = 0.5,
        double down = 0.5)
    {
        var pixel = new byte[4];
        var x = cell * Cell + (int)(Cell * across);
        var y = (int)(Cell * down);
        Marshal.Copy(image.DataPointer + (y * Cell * cells + x) * 4, pixel, 0, 4);
        return pixel;
    }

    internal static void AssertColor(byte[] bgra, int r, int g, int b, string what) =>
        Assert.That(new int[] { bgra[2], bgra[1], bgra[0] }, Is.EqualTo(new[] { r, g, b }).Within(6), what);
}
