using Adamantium.ECS;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>A world's launch sections: none at first, each found by its name once set, the last of two of one name, and
/// all of them taken anew by the next set.</summary>
[TestFixture]
public class LaunchSectionsTests
{
    [Test]
    public void Sections_AreFoundByName_TheLastOfOneName_AndReplacedWhole()
    {
        var sections = new LaunchSections();
        var none = sections.TryGet("Physics", out _);
        sections.Set(
        [
            new LaunchSection { Name = "Physics", Data = [1] },
            new LaunchSection { Name = "Module.Water", Data = [2] },
            new LaunchSection { Name = "Physics", Data = [3] },
            new LaunchSection { Name = null, Data = [4] },
            new LaunchSection { Name = "Empty", Data = null }
        ]);
        sections.TryGet("Physics", out var physics);
        sections.TryGet("Module.Water", out var water);
        var empty = sections.TryGet("Empty", out _);
        sections.Set([new LaunchSection { Name = "Module.Water", Data = [5] }]);
        var physicsLeft = sections.TryGet("Physics", out _);
        sections.TryGet("Module.Water", out var waterAgain);

        Assert.Multiple(() =>
        {
            Assert.That(none, Is.False, "none at first");
            Assert.That(physics, Is.EqualTo(new byte[] { 3 }), "the last of one name");
            Assert.That(water, Is.EqualTo(new byte[] { 2 }));
            Assert.That(empty, Is.False, "a section with nothing in it is none");
            Assert.That(physicsLeft, Is.False, "replaced whole");
            Assert.That(waterAgain, Is.EqualTo(new byte[] { 5 }));
        });
    }
}
