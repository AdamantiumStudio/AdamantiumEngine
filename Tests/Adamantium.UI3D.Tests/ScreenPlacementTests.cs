using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.UI3D.Tests;

/// <summary>Where an entity's controls stand on the screen: projected by the camera, one above another over the point.
/// </summary>
[TestFixture]
public class ScreenPlacementTests
{
    private const float Width = 200;
    private const float Height = 100;

    // A camera at the origin looking along +Z, 90 degrees wide.
    private static readonly Matrix4x4F ViewProjection =
        Matrix4x4.CreatePerspectiveFovLH(MathF.PI / 2, Width / Height, 0.1f, 1000f);

    [Test]
    public void APointAhead_IsProjected_ToTheMiddleOfTheScreen()
    {
        var shown = ScreenPlacement.TryProject(new Vector3F(0, 0, 10), Vector3F.UnitZ, ViewProjection, Width, Height, 0,
            out var pixel);

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.True);
            Assert.That(pixel.X, Is.EqualTo(Width / 2).Within(0.01f));
            Assert.That(pixel.Y, Is.EqualTo(Height / 2).Within(0.01f));
        });
    }

    [Test]
    public void APointBehindTheCamera_IsNotShown()
    {
        var shown = ScreenPlacement.TryProject(new Vector3F(0, 0, -10), Vector3F.UnitZ, ViewProjection, Width, Height,
            0, out _);

        Assert.That(shown, Is.False);
    }

    [TestCase(10f, 20f, ExpectedResult = true)]
    [TestCase(30f, 20f, ExpectedResult = false)]
    [TestCase(30f, 0f, ExpectedResult = true)]
    public bool APoint_IsShown_NoFartherThanTheFarthestDistance(float distance, float farthest)
    {
        return ScreenPlacement.TryProject(new Vector3F(0, 0, distance), Vector3F.UnitZ, ViewProjection, Width, Height,
            farthest, out _);
    }

    [Test]
    public void Controls_StandOneAboveAnother_TheFirstOnTop_TheLastOnThePoint()
    {
        SizeF[] sizes = [new(60, 20), new(112, 8)];
        var placed = new RectangleF[2];

        ScreenPlacement.Stack(new Vector2F(100, 50), sizes, 4, placed);

        Assert.Multiple(() =>
        {
            Assert.That(placed[1], Is.EqualTo(new RectangleF(44, 42, 112, 8)), "the bar, its bottom on the point");
            Assert.That(placed[0], Is.EqualTo(new RectangleF(70, 18, 60, 20)), "the text, 4 pixels above the bar");
        });
    }

    // An empty text or a badge with no number between a name and a bar: the name stands a gap above the bar, as without.
    [Test]
    public void AControlOfNoHeight_TakesNoRoom_NorAGap()
    {
        SizeF[] sizes = [new(60, 20), default, new(112, 8)];
        var placed = new RectangleF[3];

        ScreenPlacement.Stack(new Vector2F(100, 50), sizes, 4, placed);

        Assert.That(placed[0], Is.EqualTo(new RectangleF(70, 18, 60, 20)));
    }

    [Test]
    public void Controls_StandOnWholePixels()
    {
        SizeF[] sizes = [new(61, 20)];
        var placed = new RectangleF[1];

        ScreenPlacement.Stack(new Vector2F(100.4f, 50.6f), sizes, 4, placed);

        Assert.That(placed[0], Is.EqualTo(new RectangleF(70, 31, 61, 20)));
    }

    [TestCase(5f, 0f, 10f, ExpectedResult = 0.5f)]
    [TestCase(-1f, 0f, 10f, ExpectedResult = 0f)]
    [TestCase(12f, 0f, 10f, ExpectedResult = 1f)]
    [TestCase(5f, 10f, 10f, ExpectedResult = 0f)]
    public float ABar_IsFilled_AsFarAsItsValueIsFromItsMinimumTowardsItsMaximum(float value, float minimum,
        float maximum)
    {
        return new ProgressBar { Value = value, Minimum = minimum, Maximum = maximum }.Filled;
    }
}
