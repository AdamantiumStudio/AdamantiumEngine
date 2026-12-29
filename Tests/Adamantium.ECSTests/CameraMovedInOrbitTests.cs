using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.ECSTests;

// The editor's move tool sets a camera's position; one hung on what it follows used to be put straight back in its orbit.
[TestFixture]
public class CameraMovedInOrbitTests
{
    private static readonly CameraType[] Orbits = [CameraType.ThirdPersonFree, CameraType.ThirdPersonFreeAlt, CameraType.ThirdPersonLocked];

    private static (Entity Subject, Camera Camera) Hung(CameraType orbit)
    {
        var subject = new Entity(null, "Car");
        subject.Transform.Position = new WorldPosition(0, -0.6, -15);
        subject.Transform.Rotation = new Quaternion<double>(0, 1, 0, 0);
        var camera = new Camera(60, 800, 600, 0.1f, 10000f);
        new Entity(subject, "Camera").AddComponent(camera);
        camera.Update(new AppTime());
        camera.SetThirdPersonCamera(subject, new Vector3F(-10, 0, 0), orbit, distanceToObject: 7);
        camera.Update(new AppTime());
        return (subject, camera);
    }

    [TestCaseSource(nameof(Orbits))]
    public void Moved_ItStaysWherePut_LookingAtWhatItFollows(CameraType orbit)
    {
        var (subject, camera) = Hung(orbit);
        var put = new WorldPosition(1.5, -3, 9);
        camera.Owner.Transform.Position = put;
        for (var frame = 0; frame < 5; frame++)
            camera.Update(new AppTime());

        Assert.That((camera.Owner.Transform.Position - put).Length(), Is.LessThan(1e-3), $"{camera.Owner.Transform.Position} instead of {put}");
        Assert.That(camera.Radius, Is.EqualTo(put.ToVector().Length()).Within(1e-3));
        var toSubject = Vector3<double>.Normalize(subject.Transform.WorldPosition - camera.Owner.Transform.WorldPosition);
        Assert.That(Vector3<double>.Dot(camera.Forward, toSubject), Is.GreaterThan(0.999), $"looks {camera.Forward}, the subject is {toSubject}");
    }

    [Test]
    public void MovedLocked_ItKeepsItsPlaceBehindWhatItFollows_AsThatTurns()
    {
        var (subject, camera) = Hung(CameraType.ThirdPersonLocked);
        var put = new WorldPosition(0, -3, 8);
        camera.Owner.Transform.Position = put;
        camera.Update(new AppTime());

        subject.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(Vector3<double>.UnitY, double.Pi / 2) * subject.Transform.Rotation;
        camera.Reorbit();
        camera.Update(new AppTime());

        Assert.That((camera.Owner.Transform.Position - put).Length(), Is.LessThan(1e-3), $"{camera.Owner.Transform.Position} instead of {put}");
    }

    [TestCaseSource(nameof(Orbits))]
    public void NotMoved_ItsOrbitIsLeftAsItWas(CameraType orbit)
    {
        var (_, camera) = Hung(orbit);
        var rotation = camera.Rotation;
        for (var frame = 0; frame < 5; frame++)
            camera.Update(new AppTime());

        Assert.That(camera.Radius, Is.EqualTo(7));
        Assert.That(camera.Rotation, Is.EqualTo(rotation));
    }
}
