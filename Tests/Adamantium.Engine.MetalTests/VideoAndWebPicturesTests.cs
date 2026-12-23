using System.Runtime.InteropServices;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.MetalTests;

/// <summary>Pictures as macOS gives them - NV12 of a video, BGRA of a web page, each in an IOSurface - copied on the card
/// into a shared surface and drawn as the colors they are.</summary>
[TestFixture]
public class VideoAndWebPicturesTests
{
    private const int Side = 32;
    private const int Half = Side / 2;

    // Red and green of BT.709 in television's range, as Y', Cb, Cr.
    private static readonly byte[] RedOfVideo = [63, 102, 240];
    private static readonly byte[] GreenOfVideo = [173, 42, 26];

    private static readonly SurfaceFormat Nv12 = PixelFormat.G8_B8R8_2PLANE_420_UNORM;
    private static readonly SurfaceFormat Bgra = PixelFormat.B8G8R8A8_UNORM;
    private static readonly YCbCrConversion Bt709 = new(Nv12, YCbCrMatrix.Bt709, YCbCrRange.Limited);
    private static readonly Rectangle<int> Whole = new(0, 0, Side, Side);

    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _producer;
    private IGraphicsDevice _panel;
    private Effect _effect;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _producer = _metal.CreateRenderDevice();
        _panel = _metal.CreateRenderDevice();
        _effect = Compile("Sampler2D Picture;", "Picture.Sample(uv)");
    }

    [TearDown]
    public void CloseCard()
    {
        _effect?.Dispose();
        _metal?.Dispose();
    }

    [Test]
    public void AVideoFrame_IsDrawnAsItsColors_AndTheNextOneOverIt()
    {
        using var picture = new SystemPicture(Side, Side, SystemPicture.Nv12);
        using var surface = SharedSurface.CreateInDevice(_producer, Side, Side, Bt709);
        using var taken = SharedSurface.Import(_panel, surface.Descriptor);

        FillVideo(picture, 0, Side, RedOfVideo);
        Assert.That(Copy(surface, picture, 1, Whole), Is.True);
        var first = Draw(taken);

        // Done with on return: what is written into the picture then is no longer read.
        FillVideo(picture, 0, Half, GreenOfVideo);
        Copy(surface, picture, 2, new Rectangle<int>(0, 0, Half, Side));
        FillVideo(picture, 0, Side, [16, 128, 128]);
        var second = Draw(taken);

        Assert.Multiple(() =>
        {
            AssertColor(first, Half, Half, Colors.Red);
            AssertColor(second, Half / 2, Half, Colors.Lime);
            AssertColor(second, Half + Half / 2, Half, Colors.Red);
            Assert.That(_metal.IsLost, Is.False);
        });
    }

    [Test]
    public void APage_IsCopied_WhereItChanged()
    {
        using var picture = new SystemPicture(Side, Side, SystemPicture.Bgra);
        using var surface = SharedSurface.CreateInDevice(_producer, Side, Side, Bgra);
        using var taken = SharedSurface.Import(_panel, surface.Descriptor);

        picture.Fill(0, 0, 0, Side, Side, 0, 0, 255, 255);
        Copy(surface, picture, 1, Whole);
        var first = Draw(taken);
        picture.Fill(0, 0, 0, Side, Side, 255, 0, 0, 255);
        Copy(surface, picture, 2, new Rectangle<int>(Half, Half, Side, Side), new Rectangle<int>(-8, -8, 12, 12));
        var second = Draw(taken);

        Assert.Multiple(() =>
        {
            AssertColor(first, Half, Half, Colors.Red);
            AssertColor(second, 1, 1, Colors.Blue);
            AssertColor(second, 6, 6, Colors.Red);
            AssertColor(second, Side - 2, Side - 2, Colors.Blue);
            AssertColor(second, Side - 2, 2, Colors.Red);
        });
    }

    // A region of odd edges is of whole texels of color, and one outside is no frame.
    [Test]
    public void ARegionOfAVideoFrame_IsWidenedToItsColor()
    {
        using var picture = new SystemPicture(Side, Side, SystemPicture.Nv12);
        using var surface = SharedSurface.CreateInDevice(_producer, Side, Side, Bt709);
        using var taken = SharedSurface.Import(_panel, surface.Descriptor);
        FillVideo(picture, 0, Side, RedOfVideo);
        Copy(surface, picture, 1, Whole);
        Draw(taken);

        FillVideo(picture, 0, Side, GreenOfVideo);
        Assert.That(Copy(surface, picture, 2, new Rectangle<int>(Side, 0, 4, 4)), Is.False);
        Assert.That(Copy(surface, picture, 2, new Rectangle<int>(9, 9, 13, 13)), Is.True);
        var drawn = Draw(taken);

        Assert.Multiple(() =>
        {
            AssertColor(drawn, 15, 15, Colors.Lime);
            Assert.That(drawn[(9 * Side + 9) * 4 + 1], Is.GreaterThan(100), "the first pixel of the region");
            AssertColor(drawn, 5, 5, Colors.Red);
            AssertColor(drawn, 26, 26, Colors.Red);
        });
    }

    // A decoder's picture is of whole blocks, larger than what is shown; one of another size comes as a window is resized.
    [TestCase(Side + 16, Side + 8)]
    [TestCase(Side + 1, Side + 1)]
    [TestCase(Half + 1, Half + 1)]
    public void APictureOfAnotherSize_IsCopied_WhereBothAre(int width, int height)
    {
        using var video = new SystemPicture(width, height, SystemPicture.Nv12);
        using var page = new SystemPicture(width, height, SystemPicture.Bgra);
        using var ofVideo = SharedSurface.CreateInDevice(_producer, Side, Side, Bt709);
        using var ofPage = SharedSurface.CreateInDevice(_producer, Side, Side, Bgra);
        using var takenVideo = SharedSurface.Import(_panel, ofVideo.Descriptor);
        using var takenPage = SharedSurface.Import(_panel, ofPage.Descriptor);
        video.Fill(0, 0, 0, width, height, RedOfVideo[0]);
        video.Fill(1, 0, 0, (width + 1) / 2, (height + 1) / 2, RedOfVideo[1], RedOfVideo[2]);
        page.Fill(0, 0, 0, width, height, 0, 0, 255, 255);
        Rectangle<int>[] regions = [new(0, 0, width, height)];

        ofVideo.CopyFrom(_producer, video.Surface, SharedHandleType.IOSurface, (uint)width, (uint)height, regions, 1);
        ofPage.CopyFrom(_producer, page.Surface, SharedHandleType.IOSurface, (uint)width, (uint)height, regions, 1);

        // The last pixel both have, less the one whose color is mixed with what is beyond.
        var last = Math.Min(Side, Math.Min(width, height) / 2 * 2) - 3;
        Assert.Multiple(() =>
        {
            AssertColor(Draw(takenVideo), last, last, Colors.Red);
            AssertColor(Draw(takenPage), last, last, Colors.Red);
            Assert.That(_metal.IsLost, Is.False);
        });
    }

    // As a decoder without the card's help gives them: from memory, whole or in regions.
    [Test]
    public void AVideoFrameInMemory_IsWritten_RegionByRegion()
    {
        using var surface = SharedSurface.CreateInDevice(_producer, Side, Side, Bt709);
        using var taken = SharedSurface.Import(_panel, surface.Descriptor);

        surface.WriteRegions(_producer, [new TextureRegionUpdate(0, 0, 0, 0, Side, Side, Join(RedOfVideo))], 1);
        _producer.DeviceWaitIdle();
        var first = Draw(taken);
        byte[] corner = [.. Repeat([GreenOfVideo[0]], Half * Half),
            .. Repeat([GreenOfVideo[1], GreenOfVideo[2]], Half * Half / 4)];
        surface.WriteRegions(_producer, [new TextureRegionUpdate(0, 0, Half, Half, Half, Half, corner)], 2);
        _producer.DeviceWaitIdle();
        var second = Draw(taken);

        Assert.Multiple(() =>
        {
            AssertColor(first, Half, Half, Colors.Red);
            AssertColor(second, Half + Half / 2, Half + Half / 2, Colors.Lime);
            AssertColor(second, Half / 2, Half + Half / 2, Colors.Red);
            AssertColor(second, Half + Half / 2, Half / 2, Colors.Red);
            Assert.That(() => surface.WriteRegions(_producer,
                [new TextureRegionUpdate(0, 0, 1, 0, 2, 2, new byte[6])], 3), Throws.ArgumentException);
        });
    }

    [Test]
    public void FramesOfOtherMatrices_AndPlainPictures_ShareOneEffect()
    {
        var full = new YCbCrConversion(Nv12, YCbCrMatrix.Bt601, YCbCrRange.Full);
        using var red = CreatePicture(Nv12, Bt709, Join(RedOfVideo));
        using var green = CreatePicture(Nv12, full, Join([150, 43, 21]));
        using var blue = CreatePicture(Bgra, null, Repeat([255, 0, 0, 255], Side * Side));

        Assert.Multiple(() =>
        {
            AssertColor(Draw(red), Half, Half, Colors.Red);
            AssertColor(Draw(green), Half, Half, Colors.Lime);
            AssertColor(Draw(blue), Half, Half, Colors.Blue);
            AssertColor(Draw(red), Half, Half, Colors.Red);
        });
    }

    [Test]
    public void WhatIsNotTaken_IsRefused()
    {
        using var gray = new SystemPicture(Side, Side, SystemPicture.Gray);
        using var page = new SystemPicture(Side, Side, SystemPicture.Bgra);
        using var video = SharedSurface.CreateInDevice(_producer, Side, Side, Bt709);
        using var plain = SharedSurface.CreateInDevice(_producer, Side, Side, Bgra);
        using var frame = CreatePicture(Nv12, Bt709, Join(RedOfVideo));
        using var separate = Compile("Texture2D Picture; SamplerState Smooth;", "Picture.Sample(Smooth, uv)");
        using var target = RenderTarget.New(_panel, Side, Side, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);

        Assert.Multiple(() =>
        {
            Assert.That(SharedSurface.CanCopyFrom(_producer, SharedHandleType.IOSurface, Nv12), Is.True);
            Assert.That(SharedSurface.CanCopyFrom(_producer, SharedHandleType.IOSurface, Bgra), Is.True);
            Assert.That(SharedSurface.CanCopyFrom(_producer, SharedHandleType.IOSurface, PixelFormat.R8_UNORM), Is.False);
            Assert.That(SharedSurface.CanCopyFrom(_producer, SharedHandleType.D3D11Texture, Bgra), Is.False);
            Assert.That(() => Copy(plain, gray, 1, Whole), Throws.TypeOf<NotSupportedException>());
            Assert.That(() => Copy(video, page, 1, Whole), Throws.TypeOf<NotSupportedException>());
            Assert.That(() => plain.CopyFrom(_producer, 0, SharedHandleType.IOSurface, Side, Side, [Whole], 1),
                Throws.ArgumentException);
            Assert.That(() => plain.CopyFrom(_producer, page.Surface, SharedHandleType.D3D11Texture, Side, Side, [Whole], 1),
                Throws.TypeOf<NotSupportedException>());
            Assert.That(() => separate.Parameters["Picture"].SetResource(frame), Throws.TypeOf<NotSupportedException>());
            Assert.That(() => frame.ToImage(), Throws.TypeOf<NotSupportedException>());
            Assert.That(() => _panel.BlitImage(frame, target), Throws.TypeOf<NotSupportedException>());
            Assert.That(() => _panel.CopyIntoLayer(frame, target, 0), Throws.TypeOf<NotSupportedException>());
            Assert.That(() => _panel.CopyIntoLayer(target, frame, 0), Throws.TypeOf<NotSupportedException>());
            Assert.That(() => _panel.DescriptorManager.TextureIndex(frame), Throws.TypeOf<NotSupportedException>());
            Assert.That(() => CreatePicture(Nv12, null, Join(RedOfVideo)), Throws.ArgumentException);
            Assert.That(() => CreatePicture(Bgra, Bt709, Repeat([0, 0, 255, 255], Side * Side)), Throws.ArgumentException);
            Assert.That(() => SharedSurface.CreateInDevice(_producer, Side - 1, Side, Bt709),
                Throws.TypeOf<NotSupportedException>());
        });
    }

    private static byte[] Repeat(byte[] texel, int count) =>
        Enumerable.Repeat(texel, count).SelectMany(bytes => bytes).ToArray();

    // A whole picture of one color: Y' of every pixel, then CbCr of each 2 by 2.
    private static byte[] Join(byte[] color) =>
        [.. Repeat([color[0]], Side * Side), .. Repeat([color[1], color[2]], Half * Half)];

    private static void FillVideo(SystemPicture picture, int x, int width, byte[] color)
    {
        picture.Fill(0, x, 0, width, Side, color[0]);
        picture.Fill(1, x / 2, 0, width / 2, Half, color[1], color[2]);
    }

    private static void AssertColor(byte[] drawn, int x, int y, Color expected)
    {
        var start = (y * Side + x) * 4;
        int[] color = [drawn[start], drawn[start + 1], drawn[start + 2], drawn[start + 3]];
        Assert.That(color, Is.EqualTo(new int[] { expected.R, expected.G, expected.B, expected.A }).Within(4),
            $"at {x}, {y}");
    }

    private bool Copy(SharedSurface surface, SystemPicture picture, ulong frame, params Rectangle<int>[] regions) =>
        surface.CopyFrom(_producer, picture.Surface, SharedHandleType.IOSurface, Side, Side, regions, frame);

    private ITexture CreatePicture(SurfaceFormat format, YCbCrConversion conversion, byte[] pixels)
    {
        var description = TextureTests.Describe(Side, Side);
        description.Format = format;
        description.YCbCrConversion = conversion;
        description.Usage = TextureUsage.Sampled | TextureUsage.CopyDestination;
        return Texture.CreateFrom(_panel, description, pixels);
    }

    private Effect Compile(string parameters, string sample)
    {
        var compiled = EffectCompiler.Compile(parameters + $$"""

            float4 VS(uint id : SV_VertexID, out float2 uv : TEXCOORD0) : SV_Position
            {
                uv = float2(id == 1 ? 2 : 0, id == 2 ? 2 : 0);
                return float4(uv.x * 2 - 1, uv.y * 2 - 1, 0.5, 1);
            }
            float4 PS(float4 at : SV_Position, float2 uv : TEXCOORD0) : SV_Target { return {{sample}}; }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """, "Pictures.fx");
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        return new Effect(_panel, compiled.EffectData);
    }

    private byte[] Draw(SharedSurface taken) => Draw(taken, () => taken.FrameCopy);

    private byte[] Draw(ITexture picture) => Draw(null, () => picture);

    private byte[] Draw(SharedSurface taken, Func<ITexture> choosePicture)
    {
        using var target = RenderTarget.New(_panel, Side, Side, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
        _panel.SetRenderTargets(target);
        Assert.That(_panel.BeginDraw(beforeRenderPass: () => taken?.CopyNewestFrame(_panel)), Is.True);
        _panel.SetVertexTypes();
        _panel.PrimitiveTopology = PrimitiveType.TriangleList;
        _panel.ColorBlendEnabled = false;
        _effect.Parameters["Picture"].SetResource(choosePicture());
        _effect.Techniques[0].Passes[0].Apply();
        _panel.Draw(3, 1);
        _panel.EndDraw();
        _panel.Submit();
        _panel.FrameEnded();
        _panel.DeviceWaitIdle();

        using var image = target.ToImage();
        var pixels = new byte[Side * Side * 4];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        return pixels;
    }
}
