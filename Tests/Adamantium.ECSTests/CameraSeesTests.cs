using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>A camera tells whether a box in the world is within its view: what is ahead, however far with no far plane,
/// and not what is behind or off to a side - wherever in the world the camera stands.</summary>
[TestFixture]
public class CameraSeesTests
{
    // A camera looking along +Z from where it stands.
    private static Camera CameraAt(WorldPosition place)
    {
        var camera = new Camera(60, 800, 600, 0.1f, float.PositiveInfinity);
        var entity = new Entity(null, "Camera");
        entity.AddComponent(camera);
        entity.Transform.Position = place;
        camera.Update(new AppTime());
        return camera;
    }

    private static BoundingBox<double> BoxAt(WorldPosition center, double half = 1) =>
        new(center.ToVector() - new Vector3<double>(half), center.ToVector() + new Vector3<double>(half));

    [TestCase(0, 0, 10, true)]
    [TestCase(0, 0, 1e9, true)]
    [TestCase(0, 0, -10, false)]
    [TestCase(1000, 0, 10, false)]
    [TestCase(0, -1000, 10, false)]
    public void ABox_IsSeen_OnlyWhenAhead(double x, double y, double z, bool seen)
    {
        var camera = CameraAt(WorldPosition.Zero);

        Assert.That(camera.Sees(BoxAt(new WorldPosition(x, y, z)), camera.WorldPosition), Is.EqualTo(seen));
    }

    [TestCase(0, 0, 10, true)]
    [TestCase(0, 0, -0.5, true)]
    [TestCase(0, 0, -10, false)]
    [TestCase(1000, 0, 10, false)]
    public void ASphere_IsSeen_WhereAnyOfItIsInView(double x, double y, double z, bool seen)
    {
        var place = new WorldPosition(6_371_000, 0, 0);
        var camera = CameraAt(place);
        var sphere = new BoundingSphere<double>(new Vector3<double>(6_371_000 + x, y, z), 1);

        Assert.That(camera.Sees(sphere, camera.WorldPosition), Is.EqualTo(seen));
    }

    [TestCase(CameraProjectionType.Perspective)]
    [TestCase(CameraProjectionType.Ortho)]
    public void TheClipDepths_AreWhereTheDepthEnds(CameraProjectionType type)
    {
        var camera = new Camera(60, 800, 600, 0.1f, 500) { ProjectionType = type };
        var projection = camera.ProjectionMatrix;

        var clip = camera.GetClipDepths();

        Assert.That(DepthAt(clip.X), Is.EqualTo(1).Within(1e-3));
        Assert.That(DepthAt(clip.Y), Is.EqualTo(0).Within(1e-3));

        float DepthAt(float depth) =>
            (depth * projection.M33 + projection.M43) / (depth * projection.M34 + projection.M44);
    }

    [Test]
    public void ABoxAhead_IsSeen_FarOutInTheWorld()
    {
        var place = new WorldPosition(6_371_000, 0, 0);
        var camera = CameraAt(place);

        Assert.Multiple(() =>
        {
            Assert.That(camera.Sees(BoxAt(new WorldPosition(6_371_000, 0, 5), 0.5), camera.WorldPosition), Is.True);
            Assert.That(camera.Sees(BoxAt(new WorldPosition(6_371_000, 0, -5), 0.5), camera.WorldPosition), Is.False);
        });
    }

    [Test]
    public void ACameraWithNoFrustum_SeesEverything()
    {
        var camera = CameraAt(WorldPosition.Zero);
        camera.Frustum = default;

        Assert.That(camera.Sees(BoxAt(new WorldPosition(0, 0, -10)), camera.WorldPosition), Is.True);
    }
}
