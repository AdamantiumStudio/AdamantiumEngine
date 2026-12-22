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
        "ResourcesLeft_GoWithTheirDevice"
    ];

    private Dictionary<string, string> _reports = [];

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

    [Test]
    public void EveryCheckOfThePage_IsNamedHere()
    {
        Assert.That(_reports.Keys.Where(name => name != "End"), Is.EquivalentTo(Names));
    }

    private static void Skip(string reason)
    {
        if (Environment.GetEnvironmentVariable(NeedABrowser) == "1") Assert.Fail(reason);
        Assert.Ignore(reason);
    }
}
