using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Tools;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>What a tool draws facing the camera faces it whatever the camera hangs from.</summary>
[TestFixture]
public class ScreenSpaceFacingTests
{
    // A camera locked behind a turned car keeps its rotation in the car's axes; an icon still faces it.
    [TestCase(0.0)]
    [TestCase(90.0)]
    [TestCase(180.0)]
    public void AnIcon_FacesACameraLockedBehindATurnedCar(double carTurnDegrees)
    {
        var world = new EntityWorld(new Adamantium.Core.DependencyInjection.AdamantiumDependencyContainer(), new Satellites());
        var car = new Entity(null, "Car");
        car.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(Vector3<double>.UnitY,
            double.DegreesToRadians(carTurnDegrees));
        var camera = new Camera(60, 800, 600, 0.1f, 10000f);
        new Entity(car, "Camera").AddComponent(camera);
        world.EntityManager.AddEntity(car);
        camera.Update(new AppTime());
        camera.SetThirdPersonCamera(car, new Vector3F(-10, 0, 0), CameraType.ThirdPersonLocked, distanceToObject: 8);
        camera.Update(new AppTime());

        var facing = ScreenSpace.Facing(camera).As<double>();
        var ahead = Vector3<double>.Transform(Vector3<double>.UnitZ, facing);
        var toCar = Vector3<double>.Normalize(car.Transform.WorldPosition - camera.WorldPosition);

        Assert.That(Vector3<double>.Dot(ahead, toCar), Is.GreaterThan(0.999), "looking the camera's way");
    }
}
