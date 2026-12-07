using Adamantium.Engine.Streaming;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A cell is known by its face as well as its level and place: the same place on two faces of a cube is two
/// cells; a partition of one face never names it.</summary>
[TestFixture]
public class CellKeyTests
{
    [Test]
    public void ThePlaceOnTwoFaces_IsTwoCells()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new CellKey(3, 5, 2, Face: 1), Is.Not.EqualTo(new CellKey(3, 5, 2, Face: 4)));
            Assert.That(new CellKey(3, 5, 2, Face: 1), Is.EqualTo(new CellKey(3, 5, 2, Face: 1)));
        });
    }

    [Test]
    public void ACellOfOneFace_IsOnFaceNought()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new CellKey(3, 5, 2).Face, Is.Zero);
            Assert.That(new CellKey(3, 5, 2).ToString(), Is.EqualTo("3: 5, 2"));
            Assert.That(new CellKey(3, 5, 2, Face: 4).ToString(), Is.EqualTo("4/3: 5, 2"));
        });
    }
}
