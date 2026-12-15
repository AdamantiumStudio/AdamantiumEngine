using System;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A camera's jump to an object: from however far, its distance to the object shrinks by the same share each
/// moment, so the object grows all the way there rather than appearing at the end.</summary>
[TestFixture]
public class CameraFlightTests
{
    private const int FlightMilliseconds = 1000;
    private const double FrameSeconds = 1.0 / 50;

    [Test]
    public void AJump_HalfwayThere_IsAsManyTimesNearerAsItStillHasToGo()
    {
        var camera = new CameraTemplate().BuildEntity(null, "Camera", WorldPosition.Zero, Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, 1000f).GetComponent<Camera>();
        var body = new Entity(null, "Body");
        var target = new WorldPosition(3e8, 0, 1e9);
        body.Transform.Position = target;
        body.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, 100.0, 100.0, 100.0) });
        var start = (camera.Owner.Transform.Position - target).Length();

        camera.JumpToObject(body, FlightMilliseconds);
        for (var i = 0; i < FlightMilliseconds / 2 / 1000.0 / FrameSeconds; i++)
        {
            camera.Update(new AppTime { FrameTime = FrameSeconds });
        }

        var halfway = (camera.Owner.Transform.Position - target).Length();
        for (var i = 0; i < FlightMilliseconds / 1000.0 / FrameSeconds; i++)
        {
            camera.Update(new AppTime { FrameTime = FrameSeconds });
        }

        var end = (camera.Owner.Transform.Position - target).Length();
        var ahead = Vector3<double>.Dot(target - camera.Owner.Transform.Position, camera.Forward);
        Assert.Multiple(() =>
        {
            // The view's direction is in floats.
            Assert.That(halfway, Is.EqualTo(Math.Sqrt(start * end)).Within(1e-4).Percent);
            Assert.That(end, Is.EqualTo(camera.FocusDistance).Within(1e-4).Percent, "it stops where it frames the body");
            Assert.That(ahead, Is.EqualTo(end).Within(1e-4).Percent, "with the body straight ahead");
        });
    }
}
