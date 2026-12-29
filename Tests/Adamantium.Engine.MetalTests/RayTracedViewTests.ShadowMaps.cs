using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.MetalTests;

// The shadows drawn from the light, held against those found by rays.
public partial class RayTracedViewTests
{
    [Test]
    public void AShadowByMaps_FallsWhereRaysFindIt([Values] LightingModel lighting)
    {
        AddFloor(lighting);
        var light = AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(0.7, 0.7, 0.7), new WorldPosition(-0.7, 0.4, 0), Matt(lighting));
        AddBox(new Vector3<double>(0.5, 0.1, 0.5), new WorldPosition(0.7, 0, 0), Matt(lighting));

        AssertMapsAsRays(light, $"maps-boxes-{lighting}");
    }

    [Test]
    public void AShadowByMaps_IsCastByWhatIsOutOfTheView()
    {
        AddFloor(LightingModel.PBR);
        var light = AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(1, 0.1, 1), new WorldPosition(0, -6, 4), Matt(LightingModel.PBR));

        AssertMapsAsRays(light, "maps-out-of-view");
    }

    [Test]
    public void AShadowByMaps_HasTheHolesOfWhatCastsIt()
    {
        using var holes = MakeTexture((column, _) => new Color(30, 30, 30, column % 4 < 2 ? 255 : 0));
        AddFloor(LightingModel.PBR);
        var light = AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(1.6, 0.02, 1.6), WorldPosition.Zero, new Material
        {
            Texture = holes, AlphaMode = AlphaMode.Mask, AlphaCutoff = 0.5f, Lighting = LightingModel.PBR,
            RoughnessFactor = 1
        });

        AssertMapsAsRays(light, "maps-holes");
    }

    [Test]
    public void AShadowByMaps_BendsWithTheJoints()
    {
        AddFloor(LightingModel.PBR);
        var light = AddShadowingLight(LightType.Directional, false);
        AddCapsule(Matt(LightingModel.PBR), out var joint);
        Bend(joint, 1);

        AssertMapsAsRays(light, "maps-bent");
    }

    // Nothing shades a lone box: where the maps change its lit sides, it shades itself.
    [Test]
    public void ALoneBox_DoesNotShadeItself_ByMaps([Values(0.3, 1.1, 2.5, 5.5)] double turn)
    {
        var light = AddShadowingLight(LightType.Directional, false);
        var material = Matt(LightingModel.BlinnPhong);
        material.Faces = MaterialFaces.Front;
        var box = AddBox(new Vector3<double>(1.5, 1.2, 1.4), WorldPosition.Zero, material);
        box.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(new Vector3<float>(0.6f, 0.8f, 0), (float)turn).As<double>();
        _processor.Display = ViewDisplay.Shaded;
        _processor.HasShadowMaps = true;
        var with = Draw(ShadowEye, WorldPosition.Zero, $"maps-lone-{turn}.png");
        light.IsWithShadows = false;
        var without = Draw(ShadowEye, WorldPosition.Zero, $"maps-lone-{turn}-off.png");

        Assert.That(PixelsApart(without, new byte[without.Length], 60), Is.GreaterThan(Size * Size / 100), "lit");
        Assert.That(PixelsApart(without, with, 12), Is.LessThan(Size * Size / 400));
    }

    // Far enough from the eye for the wider squares, not all of which are drawn in every frame.
    [TestCase(35)]
    [TestCase(130)]
    public void AMovingBox_IsShadedByWhereItIs_ByMaps(double away)
    {
        var light = AddShadowingLight(LightType.Directional, false);
        var size = away / 12;
        AddBox(new Vector3<double>(away, 0.1, away), new WorldPosition(0, size, 0), Matt(LightingModel.PBR));
        var box = AddBox(new Vector3<double>(size, size, size), WorldPosition.Zero, Matt(LightingModel.PBR));
        _processor.Display = ViewDisplay.Shaded;
        _processor.HasShadowMaps = true;
        var eye = new WorldPosition(0, -away * 0.8, -away * 0.6);
        Draw(eye, WorldPosition.Zero, $"maps-moving-{away}-0.png");
        for (var step = 1; step <= 5; step++)
        {
            box.Transform.Position = new WorldPosition(step * size * 0.3, 0, 0);
            RunFrame();
            var going = ReadPicture($"maps-moving-{away}-{step}.png");
            var there = Draw(eye, WorldPosition.Zero, $"maps-moving-{away}-there.png", 10);

            Assert.That(PixelsApart(going, there, 12), Is.LessThan(Size * Size / 2000), $"step {step}");
        }

        box.Transform.Position = WorldPosition.Zero;
        light.IsWithShadows = false;
        var without = Draw(eye, WorldPosition.Zero, $"maps-moving-{away}-off.png");
        light.IsWithShadows = true;
        var with = Draw(eye, WorldPosition.Zero, $"maps-moving-{away}-on.png", 10);
        Assert.That(PixelsApart(with, without, 12), Is.GreaterThan(Size * Size / 500), "in shadow");
    }

    // As near alike as two lights are, neither has a shadow by maps: the one cannot give its up at once for the
    // other's.
    [Test]
    public void OfTwoLightsAsBright_NoneCastsAShadowByMaps()
    {
        AddFloor(LightingModel.PBR);
        var one = AddShadowingLight(LightType.Directional, false);
        var other = AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(1, 0.1, 1), WorldPosition.Zero, Matt(LightingModel.PBR));
        _processor.Display = ViewDisplay.Shaded;
        _processor.HasShadowMaps = true;
        var alike = Draw(ShadowEye, WorldPosition.Zero, "maps-two-alike.png");
        one.IsWithShadows = other.IsWithShadows = false;
        var without = Draw(ShadowEye, WorldPosition.Zero, "maps-two-off.png");

        Assert.That(PixelsApart(alike, without, 3), Is.Zero);
    }

    // All but the edges, which rays draw sharp.
    private void AssertMapsAsRays(Light light, string name)
    {
        _processor.Display = ViewDisplay.Shaded;
        var rays = Draw(ShadowEye, WorldPosition.Zero, $"{name}-rays.png");
        _processor.HasShadowMaps = true;
        var maps = Draw(ShadowEye, WorldPosition.Zero, $"{name}-maps.png");
        light.IsWithShadows = false;
        var without = Draw(ShadowEye, WorldPosition.Zero, $"{name}-off.png");

        var shadow = PixelsApart(rays, without, 30);
        var apart = PixelsApart(rays, maps, 30);
        TestContext.Out.WriteLine($"in shadow {shadow}, apart {apart}");
        Assert.That(shadow, Is.GreaterThan(Size * Size / 100));
        Assert.That(apart, Is.LessThan(shadow / 5));
    }
}
