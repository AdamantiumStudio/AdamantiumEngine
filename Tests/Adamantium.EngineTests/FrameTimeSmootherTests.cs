using System;
using System.Linq;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A loop's frame times evened out: neighbors alike, the whole as long as measured.</summary>
[TestFixture]
public class FrameTimeSmootherTests
{
    [Test]
    public void FramesRunInBunches_AreGivenNearlyEvenTimes()
    {
        var smoother = new FrameTimeSmoother();
        var measured = Bunches(100);

        var given = measured.Select(smoother.Next).ToArray()[30..];

        Assert.That(given.Max() / given.Min(), Is.LessThan(2), "measured they differ sixfold");
    }

    [Test]
    public void TheTimeGiven_IsTheTimeMeasured_InTheEnd()
    {
        var smoother = new FrameTimeSmoother();
        var measured = Bunches(1000);

        var given = measured.Sum(smoother.Next);

        Assert.That(given, Is.EqualTo(measured.Sum()).Within(0.1));
    }

    [Test]
    public void AnEvenLoop_IsGivenItsOwnTimes()
    {
        var smoother = new FrameTimeSmoother();

        for (var frame = 0; frame < 10; frame++)
            Assert.That(smoother.Next(0.016), Is.EqualTo(0.016).Within(1e-12), $"frame {frame}");
    }

    [Test]
    public void AGap_IsGivenAsItIs_AndChangesNoFrameAfter()
    {
        var smoother = new FrameTimeSmoother();
        smoother.Next(0.016);

        Assert.That(smoother.Next(0.25), Is.EqualTo(0.25));
        Assert.That(smoother.Next(0.016), Is.EqualTo(0.016).Within(1e-12));
    }

    [Test]
    public void StartedOver_TheFramesBeforeCountNoMore()
    {
        var smoother = new FrameTimeSmoother();
        smoother.Next(0.1);

        smoother.Restart();

        Assert.That(smoother.Next(0.01), Is.EqualTo(0.01));
    }

    private static double[] Bunches(int count) =>
        Enumerable.Range(0, count * 3).Select(frame => frame % 3 == 2 ? 0.06 : 0.01).ToArray();
}
