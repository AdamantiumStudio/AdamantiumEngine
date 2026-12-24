using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using CameraProjectionType = Adamantium.ECS.Components.CameraProjectionType;
using Vector3F = Adamantium.Mathematics.Vector3<float>;
using Vector4F = Adamantium.Mathematics.Vector4<float>;

namespace Adamantium.Engine.MetalTests;

// The shadows of the usual frame, held against those of the view drawn by rays.
public partial class RayTracedViewTests
{
    // The light that goes from surface to surface is in one picture alone: little of it comes off what is this dark.
    private const float Dark = 0.1f;

    [Test]
    public void Shadows_FallAsInTheViewDrawnByRays(
        [Values(LightType.Directional, LightType.Point, LightType.Spot)] LightType type, [Values] bool isSoft,
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting)
    {
        AddFloor(lighting);
        AddShadowingLight(type, isSoft);
        AddBox(new Vector3<double>(0.7, 0.7, 0.7), new WorldPosition(-0.7, 0.6, 0), Matt(lighting));
        // Few enough triangles for each to be seen.
        var ball = Add(new SphereShape { Tessellation = 12 }, Matt(lighting));
        ball.Transform.Position = new WorldPosition(0.7, 0.2, 0);

        AssertShadedAlike($"shadows-{type}-{isSoft}-{lighting}");
    }

    [Test]
    public void AShadow_IsCastByWhatIsOutOfTheView()
    {
        AddFloor(LightingModel.PBR);
        AddShadowingLight(LightType.Directional, false);
        // Over the eye: the sun shines down and back.
        AddBox(new Vector3<double>(1, 0.1, 1), new WorldPosition(0, -6, 4), Matt(LightingModel.PBR));

        AssertShadedAlike("shadows-out-of-view");
    }

    [Test]
    public void AShadow_HasTheHolesOfWhatCastsIt(
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting)
    {
        using var holes = MakeTexture((column, _) => new Color(30, 30, 30, column % 4 < 2 ? 255 : 0));
        AddFloor(LightingModel.PBR);
        AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(1.6, 0.02, 1.6), new WorldPosition(0, 0, 0), new Material
        {
            Texture = holes, AlphaMode = AlphaMode.Mask, AlphaCutoff = 0.5f, Lighting = lighting, RoughnessFactor = 1
        });

        AssertShadedAlike($"shadows-holes-{lighting}");
    }

    [Test]
    public void AShadow_OfWhatIsSeenThrough_IsAsThickAsItIs()
    {
        AddFloor(LightingModel.PBR);
        AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(1, 0.02, 1), new WorldPosition(0, 0, 0), new Material
        {
            DiffuseColor = new Vector4F(Dark, Dark, Dark, 0.4f), AlphaMode = AlphaMode.Blend,
            Faces = MaterialFaces.Front, Lighting = LightingModel.PBR, RoughnessFactor = 1
        });

        AssertShadedAlike("shadows-see-through");
    }

    [Test]
    public void AShadow_BendsWithTheJoints()
    {
        AddFloor(LightingModel.PBR);
        AddShadowingLight(LightType.Directional, false);
        AddCapsule(Matt(LightingModel.PBR), out var joint);
        Bend(joint, 1);

        AssertShadedAlike("shadows-bent");
        Bend(joint, -1);
        RunFrame();
        _processor.Display = ViewDisplay.RayTraced;
        AssertShadedAlike("shadows-bent-back");
    }

    [Test]
    public void AMesh_CastsAndTakesTheSameShadow_DrawnByMeshlets()
    {
        AddFloor(LightingModel.PBR);
        AddShadowingLight(LightType.Point, true);
        Add(new SphereShape { Tessellation = 48 }, Matt(LightingModel.PBR));
        _processor.Display = ViewDisplay.Shaded;
        var plain = Draw(ShadowEye, WorldPosition.Zero, "shadows-vertices.png");

        _processor.UsesMeshShaders = true;
        var byMeshlets = Draw(ShadowEye, WorldPosition.Zero, "shadows-meshlets.png");

        Assert.That(_processor.LastOpaquePass, Does.StartWith("Meshlet"));
        Assert.That(PixelsApart(plain, byMeshlets, 2), Is.LessThan(20));
    }

    // It stands before a floor in shadow, and is lit all the same.
    [Test]
    public void WhatNoRayMeets_TakesNoShadowOfWhatIsBehindIt()
    {
        AddFloor(LightingModel.BlinnPhong);
        AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(6, 0.1, 6), new WorldPosition(0, -8, 5), Matt(LightingModel.BlinnPhong));
        var green = Matt(LightingModel.BlinnPhong);
        green.DiffuseColor = new Vector4F(0, 0.3f, 0, 1);
        AddBox(new Vector3<double>(1, 0.1, 1), WorldPosition.Zero, green)
            .GetComponent<MeshData>().TopologyOverride = PrimitiveType.TriangleList;
        _processor.Display = ViewDisplay.Shaded;

        var picture = Draw(ShadowEye, WorldPosition.Zero, "shadows-unmet.png");

        Assert.That(PixelsLike(picture, color => color.G > 150 && color.G > color.R + 10, 0, 1), Is.GreaterThan(4000));
        Assert.That(PixelsLike(picture, color => color.G < 10, 0, 1), Is.GreaterThan(Size * Size / 2),
            "the floor is in shadow");
    }

    // Of two lights, the one whose shadows are off lights what is behind the box too.
    [Test]
    public void ALight_ShinesThroughEverything_UntilItsShadowsAreOn()
    {
        AddFloor(LightingModel.PBR);
        var light = AddShadowingLight(LightType.Directional, false);
        light.IsWithShadows = false;
        AddBox(new Vector3<double>(1, 0.1, 1), new WorldPosition(0, 0, 0), Matt(LightingModel.PBR));
        _processor.Display = ViewDisplay.Shaded;
        var without = Draw(ShadowEye, WorldPosition.Zero, "shadows-off.png");

        light.IsWithShadows = true;
        var with = Draw(ShadowEye, WorldPosition.Zero, "shadows-on.png");
        light.IsWithShadows = false;
        var again = Draw(ShadowEye, WorldPosition.Zero, "shadows-off-again.png");

        Assert.That(PixelsApart(without, again, 0), Is.Zero);
        Assert.That(PixelsApart(without, with, 60), Is.GreaterThan(Size * Size / 50));
    }

    // Of two lights each keeps to its own: drawn by rays, as in the usual frame.
    [Test]
    public void ALightWithItsShadowsOff_CastsNone_DrawnByRays([Values] bool isLampWith, [Values] bool isSunWith)
    {
        AddFloor(LightingModel.PBR);
        AddShadowingLight(LightType.Point, false).IsWithShadows = isLampWith;
        AddShadowingLight(LightType.Directional, false).IsWithShadows = isSunWith;
        AddBox(new Vector3<double>(1, 0.1, 1), WorldPosition.Zero, Matt(LightingModel.PBR));

        AssertShadedAlike($"shadows-of-two-{isLampWith}-{isSunWith}");
    }

    // With no ray to spare none of them is left to chance: the picture has no noise to clear.
    [Test]
    public void LightsWithNoShadows_AreAllThereAtOnce()
    {
        AddFloor(LightingModel.PBR);
        // Of two colors: of one, either would do for both.
        var lamp = AddShadowingLight(LightType.Point, false);
        lamp.IsWithShadows = false;
        lamp.Color = new Vector3F(1, 0, 0);
        var sun = AddShadowingLight(LightType.Directional, false);
        sun.IsWithShadows = false;
        sun.Color = new Vector3F(0, 0, 1);

        var early = Draw(ShadowEye, WorldPosition.Zero, "shadows-none-early.png", 4);
        Assert.That(_processor.RayTracedFrames, Is.InRange(1, 4));
        var late = Draw(ShadowEye, WorldPosition.Zero, "shadows-none-late.png", ClearFrames);

        Assert.That(PixelsApart(late, new byte[late.Length], 60), Is.GreaterThan(Size * Size / 10), "lit");
        Assert.That(PixelsApart(early, late, 3), Is.LessThan(Size * Size / 200), "all but the edges");
    }

    // The denoiser keeps what it drew before: the shadow turned off is not to stay in it.
    [Test]
    public void AShadowTurnedOff_LeavesAClearedPicture()
    {
        var sun = MakeRoom();
        StartMoving(EyeInRoom(0));
        var with = Draw(EyeInRoom(0), WorldPosition.Zero, "shadows-cleared-on.png", ClearFrames);

        sun.IsWithShadows = false;
        RunFrame();
        var next = ReadPicture("shadows-cleared-off.png");
        var without = Draw(EyeInRoom(0), WorldPosition.Zero, "shadows-cleared-exact.png", 1024);

        var shadow = PixelsApart(with, without, 30);
        Assert.That(shadow, Is.GreaterThan(Size * Size / 50));
        Assert.That(PixelsApart(next, without, 30), Is.LessThan(shadow / 6), "all but the noise of one frame");
    }

    // A light with no shadows lights a surface by its bent normal alone, not by its triangles.
    [Test]
    public void ACoarseBall_IsLitSmoothly_WhereALightCastsNoShadows()
    {
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = true;
        AddShadowingLight(LightType.Directional, false).IsWithShadows = false;
        var material = Matt(LightingModel.PBR);
        material.Faces = MaterialFaces.Front;
        Add(new SphereShape { Tessellation = 10 }, material);

        // From the side, where the light ends.
        AssertLitAlike(new WorldPosition(1.6, 0, -0.4), "shadows-coarse-ball");
    }

    // A mirror shows the shadow behind the eye, of a lamp whose light is all out of the view.
    [Test]
    public void AMirror_ShowsTheShadowBehindTheEye()
    {
        AddBox(new Vector3<double>(4, 4, 0.1), new WorldPosition(0, 0, 1), Mirror());
        AddBox(new Vector3<double>(6, 6, 0.1), new WorldPosition(0, 0, -12), Matt(LightingModel.PBR));
        AddBox(new Vector3<double>(1.5, 1.5, 0.1), new WorldPosition(0, 0, -11), Matt(LightingModel.PBR));
        var lamp = AddShadowingLight(LightType.Point, false);
        lamp.Owner.Transform.Position = new WorldPosition(1, 0, -9);
        lamp.Range = 4;
        lamp.Intensity = 60;
        var eye = new WorldPosition(0, 0, -4);

        var with = Draw(eye, WorldPosition.Zero, "shadows-mirrored.png", 64);
        lamp.IsWithShadows = false;
        var without = Draw(eye, WorldPosition.Zero, "shadows-mirrored-off.png", 64);

        Assert.That(PixelsApart(with, without, 30), Is.GreaterThan(Size * Size / 200));
    }

    // The usual frame has room for so many shadows; a view drawn by rays for those of all.
    [Test]
    public void AllLights_CastTheirShadows_DrawnByRays()
    {
        AddFloor(LightingModel.PBR);
        for (var other = 0; other < 40; other++)
        {
            var dim = AddShadowingLight(LightType.Directional, false);
            dim.Intensity = 0;
        }

        var last = AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(1, 0.1, 1), WorldPosition.Zero, Matt(LightingModel.PBR));
        var with = Draw(ShadowEye, WorldPosition.Zero, "shadows-traced-last-on.png", ClearFrames);
        last.IsWithShadows = false;
        var without = Draw(ShadowEye, WorldPosition.Zero, "shadows-traced-last-off.png", ClearFrames);

        Assert.That(PixelsApart(with, without, 60), Is.GreaterThan(Size * Size / 50));
    }

    // Nothing shades a lone box: where its shadows change the picture, a surface took another's. Its sides that face
    // away from the light are dark, and the picture is drawn with four samples a pixel, so its edges tell.
    [Test]
    public void TheEdgesOfALoneBox_TakeNoShadowOfTheSideBeyond(
        [Values(CameraProjectionType.Perspective, CameraProjectionType.Ortho)] CameraProjectionType projection,
        [Values(0.3, 1.1, 2.5, 5.5)] double turn)
    {
        _output.Camera.ShowProjectionAtOnce(projection, new Vector2<float>(120, 120));
        var light = AddShadowingLight(LightType.Directional, false);
        // In a flat view the depth is too coarse to hide the sides beyond right at an edge, shadows or not.
        var material = Matt(LightingModel.BlinnPhong);
        material.Faces = MaterialFaces.Front;
        var box = AddBox(new Vector3<double>(1.5, 1.2, 1.4), WorldPosition.Zero, material);
        box.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(new Vector3F(0.6f, 0.8f, 0), (float)turn).As<double>();
        _processor.Display = ViewDisplay.Shaded;
        light.IsWithShadows = false;
        var without = Draw(ShadowEye, WorldPosition.Zero, $"shadows-lone-{projection}-{turn}-off.png");

        light.IsWithShadows = true;
        var with = Draw(ShadowEye, WorldPosition.Zero, $"shadows-lone-{projection}-{turn}.png");

        Assert.That(PixelsApart(without, new byte[without.Length], 60), Is.GreaterThan(Size * Size / 100), "lit");
        // The rays of a flat view start so far off that they are millimeters out.
        Assert.That(PixelsApart(without, with, 8), Is.LessThan(projection == CameraProjectionType.Ortho ? 12 : 4));
    }

    // The eye's ray goes on through the glass to the floor, however far from the eye a flat view is cut.
    [Test]
    public void AShadow_IsSeenThroughGlass(
        [Values(CameraProjectionType.Perspective, CameraProjectionType.Ortho)] CameraProjectionType projection)
    {
        _output.Camera.ShowProjectionAtOnce(projection, new Vector2<float>(120, 120));
        AddFloor(LightingModel.PBR);
        var light = AddShadowingLight(LightType.Directional, false);
        // Over the eye, it shades all that is seen of the floor.
        AddBox(new Vector3<double>(6, 0.1, 6), new WorldPosition(0, -8, 5), Matt(LightingModel.PBR));
        AddBox(new Vector3<double>(1, 0.02, 1), WorldPosition.Zero, new Material
        {
            DiffuseColor = new Vector4F(0, 0, 0, 0.2f), AlphaMode = AlphaMode.Blend, Faces = MaterialFaces.Front,
            Lighting = LightingModel.BlinnPhong
        });
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(ShadowEye, WorldPosition.Zero, $"shadows-glass-{projection}.png");
        light.IsWithShadows = false;
        var lit = Draw(ShadowEye, WorldPosition.Zero, $"shadows-glass-{projection}-off.png");

        Assert.That(PixelsLike(lit, color => color.G > 60, 0.4, 0.6), Is.GreaterThan(Size * Size / 10));
        Assert.That(PixelsLike(shaded, color => color.G > 30, 0.4, 0.6), Is.LessThan(Size * Size / 20));
    }

    // More than one number of the shares found holds.
    [Test]
    public void ManyLamps_CastAShadowEach()
    {
        AddFloor(LightingModel.PBR);
        for (var lamp = 0; lamp < 9; lamp++)
        {
            var place = new WorldPosition(lamp % 3 - 1, 0, lamp / 3 - 1);
            var light = AddShadowingLight(LightType.Point, false);
            light.Owner.Transform.Position = place;
            light.Range = 3;
            AddBox(new Vector3<double>(0.2, 0.05, 0.2), place + new Vector3<double>(0, 0.5, 0),
                Matt(LightingModel.PBR));
        }

        AssertShadedAlike("shadows-many");
    }

    [Test]
    public void AViewThatCastsNoShadows_IsDrawnAsWithTheLightsOwnOff()
    {
        AddFloor(LightingModel.PBR);
        var light = AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(1, 1, 1), WorldPosition.Zero, Matt(LightingModel.PBR));
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(ShadowEye, WorldPosition.Zero, "shadows-on.png");

        _processor.CastsShadows = false;
        var without = Draw(ShadowEye, WorldPosition.Zero, "shadows-view-off.png");
        light.IsWithShadows = false;
        _processor.CastsShadows = true;
        var off = Draw(ShadowEye, WorldPosition.Zero, "shadows-light-off.png");

        Assert.That(PixelsApart(shaded, without, 40), Is.GreaterThan(Size * Size / 50));
        Assert.That(PixelsApart(without, off, 0), Is.Zero);
    }

    // Nothing in a still view flickers: no ray is sent another way, and none is lost.
    [Test]
    public void AStillView_IsTheSameInEveryFrame()
    {
        AddFloor(LightingModel.PBR);
        AddShadowingLight(LightType.Point, true);
        Add(new SphereShape { Tessellation = 48 }, Matt(LightingModel.PBR));
        _processor.Display = ViewDisplay.Shaded;
        var first = Draw(ShadowEye, WorldPosition.Zero, "shadows-still.png");

        for (var frame = 0; frame < 60; frame++)
        {
            RunFrame();
            Assert.That(PixelsApart(ReadPicture("shadows-still-last.png"), first, 0), Is.Zero, $"frame {frame}");
        }
    }

    private static WorldPosition ShadowEye => new(1.5, -3, -3);

    private void AddFloor(LightingModel lighting)
    {
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = true;
        AddBox(new Vector3<double>(8, 0.1, 8), new WorldPosition(0, 1, 0), Matt(lighting));
    }

    // So bright that what is dark is seen well.
    private Light AddShadowingLight(LightType type, bool isSoft)
    {
        var light = AddLight(type, new WorldPosition(0.4, -2, 1.2)).GetComponent<Light>();
        light.IsWithShadows = true;
        light.Intensity = type == LightType.Directional ? 5 : 8;
        light.Range = 8;
        light.OuterSpotAngle = 0.6f;
        light.SourceRadius = isSoft ? 0.3f : 0;
        light.SourceAngle = isSoft ? 0.2f : 0;
        return light;
    }

    private static Material Matt(LightingModel lighting) => new()
    {
        DiffuseColor = new Vector4F(Dark, Dark, Dark, 1), Lighting = lighting, RoughnessFactor = 1
    };

    private void AssertShadedAlike(string savedAs)
    {
        var traced = Draw(ShadowEye, WorldPosition.Zero, savedAs + ".png", ClearFrames);
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(ShadowEye, WorldPosition.Zero, savedAs + "-usual.png");

        Assert.That(PixelsApart(shaded, new byte[shaded.Length], 60), Is.GreaterThan(Size * Size / 10), "lit");
        Assert.That(PixelsApart(traced, shaded, 40), Is.LessThan(Size * Size / 200), "all but the edges");
    }
}
