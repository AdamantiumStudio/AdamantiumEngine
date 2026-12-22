using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>What every back end's main device does alike: its render devices, what was let go of, its loss.</summary>
[TestFixture]
public class MainGraphicsDeviceTests
{
    [Test]
    public void ADeviceAskedAboutItsFrames_CannotBeRemovedMeanwhile()
    {
        using var main = new CardlessMainDevice();
        using var started = new ManualResetEventSlim();
        Task removal = null;
        var isRemovedMeanwhile = true;
        IGraphicsDevice device = null;
        device = main.Add(member =>
        {
            if (member != "get_HasNoFramesInFlight") return null;

            removal = Task.Run(() =>
            {
                started.Set();
                main.RemoveDevice(device);
            });
            started.Wait();
            isRemovedMeanwhile = removal.Wait(TimeSpan.FromMilliseconds(200));
            return true;
        });
        var resource = new MemoryStream();
        main.RetireResource(resource);

        main.ReleaseRetired();
        var isRemovedAfterwards = removal.Wait(TimeSpan.FromSeconds(10));

        Assert.Multiple(() =>
        {
            Assert.That(isRemovedAfterwards, Is.True, "the list is let go of afterwards");
            Assert.That(isRemovedMeanwhile, Is.False, "the removal waits while the device answers");
            Assert.That(resource.CanRead, Is.False, "nothing is in flight, so the resource is disposed");
            Assert.That(main.GraphicsDevices, Is.Empty, "and the device goes afterwards");
        });
    }

    [Test]
    public void WhatWasRetired_WaitsForTheFramesOfADevice_UntilItIsRemoved()
    {
        using var main = new CardlessMainDevice();
        var device = main.Add(_ => null);
        var resource = new MemoryStream();
        main.RetireResource(resource);

        main.ReleaseRetired();
        var isHeld = resource.CanRead;
        main.RemoveDevice(device);
        main.ReleaseRetired();

        Assert.Multiple(() =>
        {
            Assert.That(isHeld, Is.True, "a frame may still read it");
            Assert.That(resource.CanRead, Is.False, "a device that is gone has no say");
        });
    }

    [Test]
    public void ADeviceOfAnotherCard_IsNotRemoved()
    {
        using var main = new CardlessMainDevice();
        using var other = new CardlessMainDevice();
        var isDisposed = false;
        var device = other.Add(member =>
        {
            isDisposed |= member == nameof(IDisposable.Dispose);
            return null;
        });

        main.RemoveDevice(device);
        main.RemoveDevice(null);

        Assert.Multiple(() =>
        {
            Assert.That(isDisposed, Is.False);
            Assert.That(other.GraphicsDevices, Is.EqualTo(new[] { device }));
        });
    }

    [Test]
    public void ALoss_IsReportedOnce()
    {
        using var main = new CardlessMainDevice();
        var reports = 0;
        main.Lost += () => reports++;

        main.ReportLost();
        main.ReportLost();

        Assert.Multiple(() =>
        {
            Assert.That(main.IsLost, Is.True);
            Assert.That(reports, Is.EqualTo(1));
        });
    }

    [Test]
    public void MemoryIsRefused_AfterAsManyAllocationsAsAsked()
    {
        using var main = new CardlessMainDevice();
        main.RefuseMemory(2, after: 1);

        bool[] refusals = [main.TakeRefusal(), main.TakeRefusal(), main.TakeRefusal(), main.TakeRefusal()];

        Assert.That(refusals, Is.EqualTo(new[] { false, true, true, false }));
    }
}
