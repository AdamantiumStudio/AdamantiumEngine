using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

/// <summary>A camera with no far plane cuts nothing however far - a planet across, a star beyond it: reversed depth goes
/// from one at the near plane down toward nought, the near plane over the distance, and never past it.</summary>
[TestFixture]
public class CameraInfiniteFarTests
{
    private const float Near = 0.1f;

    private static Camera CameraWithNoFarPlane()
    {
        var camera = new Camera(60, 800, 600, Near, float.PositiveInfinity);
        new Entity(null, "Camera").AddComponent(camera);
        camera.Update(new AppTime());
        return camera;
    }

    // The depth a point straight ahead at the distance is drawn at.
    private static float DepthAt(Camera camera, float distance)
    {
        var clip = Vector4F.Transform(new Vector4F(0, 0, distance, 1), camera.ProjectionMatrix);
        return clip.Z / clip.W;
    }

    [TestCase(1f)]
    [TestCase(1_000f)]
    [TestCase(12_742_000f)]
    [TestCase(1.5e11f)]
    public void APointAtAnyDistance_IsDrawn_AtTheNearPlaneOverItsDistance(float distance)
    {
        var depth = DepthAt(CameraWithNoFarPlane(), distance);

        Assert.That(depth, Is.GreaterThan(0).And.LessThanOrEqualTo(1));
        Assert.That(depth, Is.EqualTo(Near / distance).Within(1e-6).Percent);
    }

    [Test]
    public void TheNearPlane_IsAtOne()
    {
        Assert.That(DepthAt(CameraWithNoFarPlane(), Near), Is.EqualTo(1).Within(1e-6));
    }

    [Test]
    public void TheProjection_HoldsNumbersOnly()
    {
        var camera = CameraWithNoFarPlane();

        Assert.Multiple(() =>
        {
            foreach (var value in camera.ProjectionMatrix.ToArray())
                Assert.That(float.IsFinite(value), Is.True);
            foreach (var value in camera.UiProjection.ToArray())
                Assert.That(float.IsFinite(value), Is.True);
        });
    }
}
