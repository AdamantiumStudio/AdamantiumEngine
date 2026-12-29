using System;
using Adamantium.Graphics.Vulkan;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Which family of queues shows frames; with no surface to ask about, every family can.</summary>
[TestFixture]
public class QueueFamilyContainerTests
{
    [Test]
    public void TheGraphicsFamily_ShowsFrames_WhereverItIs()
    {
        var families = new QueueFamilyContainer(null);
        families.AddQueueFamily(new QueueFamilyInfo { FamilyIndex = 0, Type = QueueFlagBits.ComputeBit });
        families.AddQueueFamily(new QueueFamilyInfo { FamilyIndex = 1, Type = QueueFlagBits.GraphicsBit });

        Assert.That(families.GetPresentFamilyIndex(null), Is.EqualTo(1u));
    }

    [Test]
    public void WithNoFamilyThatCan_ItIsSaid()
    {
        Assert.Throws<NotSupportedException>(() => new QueueFamilyContainer(null).GetPresentFamilyIndex(null));
    }
}
