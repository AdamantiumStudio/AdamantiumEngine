using System.Runtime.InteropServices;
using Adamantium.Engine.WebGpuTests.Scene;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Multiverse;
using Adamantium.WebGpu.Tests;
using NUnit.Framework;

namespace Adamantium.Engine.WebGpuTests;

/// <summary>The checks of Adamantium.Engine.WebGpuTests.Page, all run at one opening of a browser.</summary>
[TestFixture]
public class InTheBrowserTests
{
    private const string NeedABrowser = "ADAMANTIUM_WEBGPU_TESTS_NEED_A_BROWSER";

    private static readonly string[] Names =
    [
        "TheCard_IsNamed_WithItsLimits",
        "ABufferWithAnAddress_HoldsWhatWasWritten_WhereItWasWritten",
        "DeviceMemoryThatGrows_HoldsWhatWasWrittenBefore",
        "MemoryGivenBack_IsTakenAgain",
        "ABufferWithoutAnAddress_OfAnOddLength_ComesBack",
        "DataSetAside_IsThere",
        "ATexture_ComesBack_ThoughItsRowsAreNotAsLongAsWebGpuCopies",
        "ALayerOfAnArray_ComesBack_AndARectangleOfItIsRewritten",
        "SmallerLevels_AreMadeOfTheFirst",
        "ALevelAsATextureOfItsOwn_AndACopyOfTheWhole",
        "WhatADrawingNeeds_IsMade",
        "WhatABrowserCannotDo_SaysWhatDoesInstead",
        "MemoryRefused_IsTold_AndTheNextIsGiven",
        "ResourcesLeft_GoWithTheirDevice",
        "ACanvas_ShowsEachFrame_AlsoOnceItHasAnotherSize",
        "ADrawOnACanvasJustResized_IsInItsFirstFrame",
        "ADrawOnACanvas_WaitsForItsShaders_WhileTheFrameBeforeStays",
        "ACanvasSeenThrough_HasTheAlphaDrawn",
        "ACanvasThePageLacks_IsRefused",
        "AFrame_LeavesLittleGarbage"
    ];

    private const string Drawn = "data:";
    private const int NearestColor = 3;
    private const int MostDifferent = 8;

    private Dictionary<string, string> _reports = [];
    private IMainGraphicsDevice _vulkan;

    [OneTimeSetUp]
    public void OpenVulkan()
    {
        try
        {
            _vulkan = GraphicsDeviceFactory.Create().WithVulkanBackend().Build()
                .CreateMainDevice(GraphicsSettings.CreateDefault(), "WebGpuTests", false);
        }
        catch (Exception error)
        {
            TestContext.Progress.WriteLine($"No Vulkan to compare with: {error.Message}");
        }
    }

    [OneTimeTearDown]
    public void CloseVulkan() => _vulkan?.Dispose();

    [OneTimeSetUp]
    public async Task RunThePage()
    {
        var program = PageBrowser.Find();
        if (program == null)
        {
            Skip("This machine has neither Edge nor Chrome.");
            return;
        }

        var page = Path.Combine(TestContext.CurrentContext.TestDirectory, "WebGpuPage", "wwwroot");
        using var server = new PageServer(page);
        using (PageBrowser.Open(program, server.Address))
        {
            await server.Ended.WaitAsync(TimeSpan.FromMinutes(3));
        }

        _reports = new Dictionary<string, string>(server.Reports);
        if (_reports.TryGetValue("NoAdapter", out var reason)) Skip(reason);
        if (_reports.TryGetValue("Page", out var failure)) Assert.Fail(failure);
    }

    [TestCaseSource(nameof(Names))]
    public void Check(string name)
    {
        Assert.That(_reports, Does.ContainKey(name), "the page did not run it");
        Assert.That(_reports[name], Is.Empty);
    }

    [TestCaseSource(typeof(Pictures), nameof(Pictures.Names))]
    public async Task APictureOfThePage_IsTheOneVulkanDraws(string name)
    {
        Assert.That(_reports, Does.ContainKey(name), "the page did not draw it");
        Assert.That(_reports[name], Does.StartWith(Drawn), "drawn without errors");
        var inBrowser = Convert.FromBase64String(_reports[name][Drawn.Length..]);
        if (_vulkan == null) Assert.Ignore("No Vulkan here to compare with.");

        var expected = await Pictures.DrawAsync(_vulkan.CreateRenderDevice(), name);

        var different = CountDifferent(expected, inBrowser);
        if (different > MostDifferent)
        {
            Assert.Fail($"{different} pixels differ: {Save(expected, name, "vulkan")}, " +
                        Save(inBrowser, name, "webgpu"));
        }

        Assert.That(expected.Chunk(4).Select(pixel => BitConverter.ToInt32(pixel)).Distinct().Count(),
            Is.GreaterThan(1), "something is drawn");
    }

    [Test]
    public void EveryCheckOfThePage_IsNamedHere()
    {
        Assert.That(_reports.Keys.Where(name => name != "End"), Is.EquivalentTo(Names.Concat(Pictures.Names)));
    }

    private static int CountDifferent(byte[] left, byte[] right)
    {
        Assert.That(right, Has.Length.EqualTo(left.Length));
        var different = 0;
        for (var i = 0; i < left.Length; i += 4)
        {
            // A smooth picture is filtered to the card's own precision, which each API rounds as it does.
            var farthest = Enumerable.Range(i, 4).Max(channel => Math.Abs(left[channel] - right[channel]));
            if (farthest > NearestColor) different++;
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

    private static void Skip(string reason)
    {
        if (Environment.GetEnvironmentVariable(NeedABrowser) == "1") Assert.Fail(reason);
        Assert.Ignore(reason);
    }
}
