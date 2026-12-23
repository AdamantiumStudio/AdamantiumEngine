using System.Collections.Generic;
using System.Linq;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A component's values in a scene: found by the names its properties have, and by those they had.</summary>
[TestFixture]
public class ComponentFieldsTests
{
    [Test]
    public void AValueSavedUnderAnOldName_GoesToEveryPropertyThatHadIt()
    {
        var raft = new Raft();

        ComponentFields.Read([new SceneValue("Size", "250.5"), new SceneValue("Draft", "3")], raft, typeof(Component));

        Assert.Multiple(() =>
        {
            Assert.That(raft.Width, Is.EqualTo(250.5f));
            Assert.That(raft.Length, Is.EqualTo(250.5f));
            Assert.That(raft.Draft, Is.EqualTo(3));
        });
    }

    [Test]
    public void OnlyTheNamesOfNow_AreWritten()
    {
        var values = new List<SceneValue>();

        ComponentFields.Write(new Raft { Width = 4, Length = 6 }, typeof(Component), values, []);

        Assert.That(values.Select(value => value.Name), Is.EquivalentTo(new[] { "Width", "Length", "Draft" }));
    }
}
