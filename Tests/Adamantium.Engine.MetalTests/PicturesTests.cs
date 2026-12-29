using System.Runtime.InteropServices;
using Adamantium.Engine.WebGpuTests.Scene;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.MetalTests;

/// <summary>What the engine draws with Metal is what it draws with Vulkan.</summary>
[TestFixture]
public class PicturesTests
{
    private const int NearestColor = 3;
    private const int MostDifferent = 8;

    private static readonly Color Background = new(20, 30, 40, 255);

    private IMainGraphicsDevice _metal;

    // Vulkan's driver on the Mac ends the process over the one and draws the other wrong: their colors are told below.
    private static IEnumerable<string> Compared => Pictures.Names.Except([
        nameof(Pictures.APassWithoutAPixelShader_WritesTheDepthAlone),
        nameof(Pictures.AStencilTest_WithoutAStencil_IsNone)
    ]);

    [OneTimeSetUp]
    public void OpenCard() => _metal = Cards.OpenMetal();

    [OneTimeTearDown]
    public void CloseCard() => _metal?.Dispose();

    [TestCaseSource(nameof(Compared))]
    public async Task APicture_IsTheOneVulkanDraws(string name)
    {
        using var vulkan = Cards.OpenVulkan();
        var expected = await Pictures.DrawAsync(vulkan.CreateRenderDevice(), name);

        var drawn = await Pictures.DrawAsync(_metal.CreateRenderDevice(), name);

        var different = CountDifferent(expected, drawn);
        if (different > MostDifferent)
        {
            Assert.Fail($"{different} pixels differ: {Save(expected, name, "vulkan")}, {Save(drawn, name, "metal")}");
        }

        Assert.That(expected.Chunk(4).Select(pixel => BitConverter.ToInt32(pixel)).Distinct().Count(),
            Is.GreaterThan(1), "something is drawn");
    }

    [Test]
    public async Task APassWithoutAPixelShader_WritesTheDepthAlone()
    {
        var drawn = await Pictures.DrawAsync(_metal.CreateRenderDevice(),
            nameof(Pictures.APassWithoutAPixelShader_WritesTheDepthAlone));

        Assert.Multiple(() =>
        {
            Assert.That(ColorAt(drawn, 32, 32), Is.EqualTo(Background), "behind the depth written");
            Assert.That(ColorAt(drawn, 8, 40), Is.EqualTo(Colors.Red), "beside it");
            Assert.That(ColorAt(drawn, 32, 8), Is.EqualTo(Background), "above what is drawn");
        });
    }

    [Test]
    public async Task AStencilTest_WithoutAStencil_IsNone()
    {
        var drawn = await Pictures.DrawAsync(_metal.CreateRenderDevice(),
            nameof(Pictures.AStencilTest_WithoutAStencil_IsNone));

        Assert.Multiple(() =>
        {
            Assert.That(ColorAt(drawn, 32, 32), Is.EqualTo(new Color(255, 0, 255, 255)));
            Assert.That(ColorAt(drawn, 32, 8), Is.EqualTo(Background));
        });
    }

    private static Color ColorAt(byte[] pixels, int x, int y)
    {
        var start = (y * Pictures.Side + x) * 4;
        return new Color(pixels[start + 2], pixels[start + 1], pixels[start], pixels[start + 3]);
    }

    private static int CountDifferent(byte[] left, byte[] right)
    {
        Assert.That(right, Has.Length.EqualTo(left.Length));
        var different = 0;
        for (var i = 0; i < left.Length; i += 4)
        {
            var farthest = Enumerable.Range(i, 4).Max(channel => Math.Abs(left[channel] - right[channel]));
            if (farthest > NearestColor)
            {
                different++;
            }
        }

        return different;
    }

    private static string Save(byte[] pixels, string name, string suffix)
    {
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{name}.{suffix}.png");
        using var image = Image.New2D(Pictures.Side, Pictures.Side, 1, PixelFormat.B8G8R8A8_UNORM);
        Marshal.Copy(pixels, 0, image.DataPointer, pixels.Length);
        image.Save(path, ImageFileType.Png);
        return path;
    }
}
