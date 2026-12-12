extern alias engine;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using engine::Adamantium.Engine.Managers;
using engine::Adamantium.Engine.Templates.Lights;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    // A processor derived from the scene's is given, as it draws into the scene, the lights its meshes are lit by - the
    // sun first, then the lamp, with each cluster's list of them - and the environment the eye lies in: the capture round
    // it, the sky's cubes in the places no capture takes.
    [Test]
    public void WhatIsDrawnIntoTheScene_IsGivenTheViewsLightsAndEnvironment()
    {
        _rendering.DetachProcessor(_processor);
        var remembering = new RememberingSceneProcessor();
        _rendering.AttachProcessor(remembering);
        _processor = remembering;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -2);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        lights.AddLight(new LightTemplate().BuildEntity(null, "Sun", LightType.Directional));
        var lamp = new LightTemplate().BuildEntity(null, "Lamp", LightType.Point);
        lamp.Transform.Position = new WorldPosition(0, -1, 0);
        lights.AddLight(lamp);
        AddRoom(Red, Green, Blue, Yellow, Magenta, Cyan);
        AddCapture(WorldPosition.Zero, 8f, 10f);
        RunFrames();

        var seen = remembering.Lights;
        Assert.Multiple(() =>
        {
            Assert.That(seen.Count, Is.EqualTo(2u), "the sun and the lamp");
            Assert.That(seen.DirectionalCount, Is.EqualTo(1u), "the sun, first");
            Assert.That(seen.Lights, Is.Not.Zero, "the lights, on the card");
            Assert.That(seen.ClusterCounts, Is.Not.Zero, "how many lights each cluster has");
            Assert.That(seen.ClusterLights, Is.Not.Zero, "each cluster's lights");
            Assert.That(seen.ViewportRect, Is.EqualTo(new Vector4F(0, 0, Size, Size)), "the output's viewport");
            Assert.That(remembering.CaptureCount, Is.EqualTo(1u), "the capture round the eye");
            Assert.That(remembering.Captures, Is.Not.Zero, "the capture, on the card");
            Assert.That(remembering.SkyIrradiance, Is.Not.Null, "the sky's light");
            Assert.That(remembering.FirstCaptureIrradiance, Is.Not.SameAs(remembering.SkyIrradiance),
                "the capture's own light");
            Assert.That(remembering.SecondCaptureIrradiance, Is.SameAs(remembering.SkyIrradiance), "the sky's, never read");
            Assert.That(remembering.SecondCaptureReflection, Is.SameAs(remembering.SkyReflection), "the sky's, never read");
        });
    }
}
