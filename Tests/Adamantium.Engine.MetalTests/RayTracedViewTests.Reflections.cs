using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using CameraProjectionType = Adamantium.ECS.Components.CameraProjectionType;
using Vector3F = Adamantium.Mathematics.Vector3<float>;
using Vector4F = Adamantium.Mathematics.Vector4<float>;

namespace Adamantium.Engine.MetalTests;

// What the usual frame mirrors by rays, held against the view drawn by rays.
public partial class RayTracedViewTests
{
    private static WorldPosition MirrorEye => new(0, -0.6, -4);

    [Test]
    public void AMirror_ShowsWhatIsBehindTheEye_InTheUsualFrame(
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting)
    {
        MirrorByRays();
        AddMirrorWall(Mirror());
        AddShadowingLight(LightType.Directional, false);
        AddBehindTheEye(lighting);

        AssertMirroredAlike($"mirrors-behind-{lighting}");
    }

    [Test]
    public void AMirrorBall_ShowsTheFloorAndItsShadows(
        [Values(CameraProjectionType.Perspective, CameraProjectionType.Ortho)] CameraProjectionType projection)
    {
        _output.Camera.ShowProjectionAtOnce(projection, new Vector2<float>(100, 100));
        MirrorByRays();
        AddFloor(LightingModel.PBR);
        AddShadowingLight(LightType.Directional, false);
        AddBox(new Vector3<double>(0.6, 0.6, 0.6), new WorldPosition(-1.1, 0.65, 0), Matt(LightingModel.PBR));
        Add(new SphereShape { Tessellation = 96 }, Mirror()).Transform.Position = new WorldPosition(0.2, 0.4, 0);

        AssertMirroredAlike($"mirrors-ball-{projection}");
    }

    // The lamp lights nothing of the view: only the mirror tells of its shadows.
    [Test]
    public void AMirror_ShowsTheShadowsOfALampOutOfTheView()
    {
        MirrorByRays();
        AddMirrorWall(Mirror());
        AddBox(new Vector3<double>(6, 6, 0.1), new WorldPosition(0, 0, -12), Matt(LightingModel.PBR));
        AddBox(new Vector3<double>(0.8, 0.8, 0.1), new WorldPosition(0, 0, -10), Matt(LightingModel.PBR));
        var lamp = AddShadowingLight(LightType.Point, false);
        lamp.Owner.Transform.Position = new WorldPosition(0.4, 0, -9);
        lamp.Range = 4;
        lamp.Intensity = 60;

        var with = AssertMirroredAlike("mirrors-lamp");
        lamp.IsWithShadows = false;
        var without = AssertMirroredAlike("mirrors-lamp-off");

        Assert.That(PixelsApart(with, without, 40), Is.GreaterThan(Size * Size / 50), "a shadow in the mirror");
    }

    [Test]
    public void AMirror_ShowsWhatIsBehindGlass_ThroughIt()
    {
        MirrorByRays();
        AddMirrorWall(Mirror());
        AddShadowingLight(LightType.Directional, false);
        AddBehindTheEye(LightingModel.PBR);
        AddBox(new Vector3<double>(2, 2, 0.02), new WorldPosition(0.4, 0, -7), new Material
        {
            DiffuseColor = new Vector4F(0, 0, 0.8f, 0.5f), AlphaMode = AlphaMode.Blend, Faces = MaterialFaces.Front,
            Lighting = LightingModel.PBR, RoughnessFactor = 1
        });

        AssertMirroredAlike("mirrors-behind-glass");
    }

    [Test]
    public void Glass_MirrorsWhatIsBehindTheEye()
    {
        MirrorByRays();
        // Half of what is mirrored is seen: the sun makes up for it.
        AddShadowingLight(LightType.Directional, false).Intensity = 10;
        AddBehindTheEye(LightingModel.PBR);
        AddMirrorWall(Glass(0));

        AssertMirroredAlike("mirrors-glass");
    }

    // A card busy with other work gave a few pixels of one frame in a dozen a light that is not there.
    [Test]
    public void AMirror_StaysAsItIs_FrameAfterFrame()
    {
        MirrorByRays();
        AddShadowingLight(LightType.Directional, false).Intensity = 10;
        AddBehindTheEye(LightingModel.PBR);
        AddMirrorWall(Mirror());
        _processor.Display = ViewDisplay.Shaded;
        var first = Draw(MirrorEye, WorldPosition.Zero, "mirrors-still.png");

        for (var frame = 0; frame < 100; frame++)
        {
            RunFrame();
            Assert.That(PixelsApart(ReadPicture("mirrors-still-now.png"), first, 2), Is.Zero, $"frame {frame}");
        }
    }

    // Each pane by what was found for it, not for the other.
    [Test]
    public void OfTwoPanes_TheSmoothOneMirrors([Values] bool isNearSmooth)
    {
        MirrorByRays();
        var environment = _universe.EntityWorld.MainScene.Environment;
        AddShadowingLight(LightType.Directional, false).Intensity = 10;
        AddBehindTheEye(LightingModel.PBR);
        // Each fills the view: neither is seen alone round the other.
        AddBox(new Vector3<double>(20, 20, 0.1), new WorldPosition(0, 0, 1), Glass(isNearSmooth ? 1 : 0));
        AddBox(new Vector3<double>(20, 20, 0.1), new WorldPosition(0, 0, 0), Glass(isNearSmooth ? 0 : 1));
        _processor.Display = ViewDisplay.Shaded;
        var with = Draw(MirrorEye, WorldPosition.Zero, $"mirrors-panes-{isNearSmooth}.png");
        environment.HasTracedReflections = false;
        var without = Draw(MirrorEye, WorldPosition.Zero, $"mirrors-panes-{isNearSmooth}-off.png");

        Assert.That(PixelsApart(with, without, 30), Is.GreaterThan(Size * Size / 50));
    }

    [Test]
    public void AMirror_ShowsABentMesh_InTheUsualFrame()
    {
        MirrorByRays();
        AddMirrorWall(Mirror());
        var capsule = AddCapsule(Glowing(1, 0, 0), out var joint);
        capsule.Transform.Position = new WorldPosition(0, 0, -9);
        capsule.Transform.SetScaleFactor(2);

        AssertMirroredAlike("mirrors-straight");
        Bend(joint, MathF.PI / 2);
        AssertMirroredAlike("mirrors-bent");
    }

    // A rough surface mirrors the environment map as it did, to the last bit.
    [Test]
    public void ARoughSurface_IsDrawnAsWithNoRays([Values(0.6f, 1f)] float rough)
    {
        AddMirrorWall(new Material
        {
            Lighting = LightingModel.PBR, MetallicFactor = 1, RoughnessFactor = rough, DiffuseColor = Vector4F.One
        });
        // For rays to be sent at all.
        AddBox(new Vector3<double>(1, 1, 0.1), new WorldPosition(-1.2, 0, 0), Mirror());
        AddShadowingLight(LightType.Directional, false);
        AddBehindTheEye(LightingModel.PBR);
        _processor.Display = ViewDisplay.Shaded;
        var without = Draw(MirrorEye, WorldPosition.Zero, $"mirrors-rough-{rough}-off.png");

        _universe.EntityWorld.MainScene.Environment.HasTracedReflections = true;
        var with = Draw(MirrorEye, WorldPosition.Zero, $"mirrors-rough-{rough}.png");

        Assert.That(PixelsApart(HalfOf(with, false), HalfOf(without, false), 30), Is.Not.Zero, "the mirror");
        Assert.That(PixelsApart(HalfOf(with, true), HalfOf(without, true), 0), Is.Zero);
    }

    // As much as is not there of a surface takes no room from what is seen through it.
    [Test]
    public void GlassBehindWhatIsNotSeen_MirrorsAsWithoutIt()
    {
        MirrorByRays();
        AddShadowingLight(LightType.Directional, false).Intensity = 10;
        AddBehindTheEye(LightingModel.PBR);
        AddMirrorWall(Glass(0));
        _processor.Display = ViewDisplay.Shaded;
        var alone = Draw(MirrorEye, WorldPosition.Zero, "mirrors-uncovered.png");

        using var nothing = MakeTexture((_, _) => new Color(255, 255, 255, 0));
        for (var card = 1; card <= 2; card++)
        {
            var material = Glass(1);
            material.Texture = nothing;
            AddBox(new Vector3<double>(20, 20, 0.02), new WorldPosition(0, 0, -card), material);
        }

        var covered = Draw(MirrorEye, WorldPosition.Zero, "mirrors-covered.png");

        Assert.That(PixelsApart(alone, new byte[alone.Length], 30), Is.GreaterThan(Size * Size / 50), "seen");
        Assert.That(PixelsApart(covered, alone, 2), Is.Zero);
    }

    // As many lights of the view as cast shadows at once leave a lamp seen in a mirror its own.
    [Test]
    public void ALampOutOfTheView_ShadesInAMirror_WhateverIsBeforeIt()
    {
        MirrorByRays();
        AddMirrorWall(Mirror());
        AddBox(new Vector3<double>(6, 6, 0.1), new WorldPosition(0, 0, -12), Matt(LightingModel.PBR));
        AddBox(new Vector3<double>(0.8, 0.8, 0.1), new WorldPosition(0, 0, -10), Matt(LightingModel.PBR));
        for (var before = 0; before < 32; before++)
        {
            AddShadowingLight(LightType.Point, false).Range = 1;
        }

        var lamp = AddShadowingLight(LightType.Point, false);
        lamp.Owner.Transform.Position = new WorldPosition(0.4, 0, -9);
        lamp.Range = 4;
        lamp.Intensity = 60;
        _processor.Display = ViewDisplay.Shaded;
        var with = Draw(MirrorEye, WorldPosition.Zero, "mirrors-lamps.png");
        lamp.IsWithShadows = false;
        var without = Draw(MirrorEye, WorldPosition.Zero, "mirrors-lamps-off.png");

        Assert.That(PixelsApart(with, without, 40), Is.GreaterThan(Size * Size / 50));
    }

    [Test]
    public void AnOccludedSurface_IsAsDarkInAMirror()
    {
        MirrorByRays();
        var environment = _universe.EntityWorld.MainScene.Environment;
        environment.AmbientColor = Vector3F.One;
        environment.AmbientIntensity = 1;
        using var occlusion = MakeTexture((_, _) => new Color(80, 80, 80, 255));
        AddBox(new Vector3<double>(0.1, 6, 6), new WorldPosition(0, 0, 0), Mirror());
        AddBox(new Vector3<double>(1, 1, 1), new WorldPosition(1.2, 0, 1), new Material
        {
            DiffuseColor = Vector4F.One, Lighting = LightingModel.PBR, RoughnessFactor = 1, OcclusionTexture = occlusion
        });
        _processor.Display = ViewDisplay.Shaded;

        var picture = Draw(new WorldPosition(0.4, 0, -4), new WorldPosition(0.05, 0, 1), "mirrors-occluded.png");

        var straight = MeanAround(picture, 0.78, 0.5);
        Assert.That(straight.R, Is.InRange(40, 230));
        Assert.That((int)MeanAround(picture, 0.26, 0.5).R, Is.EqualTo(straight.R).Within(6));
    }

    [Test]
    public void AMirror_ShowsTheEnvironmentAlone_UntilTheSceneAndTheViewHaveReflections()
    {
        AddMirrorWall(Mirror());
        AddShadowingLight(LightType.Directional, false);
        AddBehindTheEye(LightingModel.PBR);
        var environment = _universe.EntityWorld.MainScene.Environment;
        _processor.Display = ViewDisplay.Shaded;
        var without = Draw(MirrorEye, WorldPosition.Zero, "mirrors-off.png");

        environment.HasTracedReflections = true;
        var with = Draw(MirrorEye, WorldPosition.Zero, "mirrors-on.png");
        _processor.ReflectionLevel = ReflectionLevel.Off;
        var viewOff = Draw(MirrorEye, WorldPosition.Zero, "mirrors-view-off.png");
        _processor.ReflectionLevel = ReflectionLevel.SharpAndBlurred;
        environment.HasTracedReflections = false;
        var sceneOff = Draw(MirrorEye, WorldPosition.Zero, "mirrors-scene-off.png");

        Assert.That(PixelsApart(with, without, 30), Is.GreaterThan(Size * Size / 50));
        Assert.That(PixelsApart(viewOff, without, 0), Is.Zero);
        Assert.That(PixelsApart(sceneOff, without, 0), Is.Zero);
    }

    // Seen in a mirror as it is seen beside it: lit alike by each model, whichever light the frame is drawn in.
    [Test]
    public void ASurfaceInAMirror_LooksAsItDoesSeenStraight([Values] bool isLinear,
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting)
    {
        MirrorByRays(isLinear);
        _universe.EntityWorld.MainScene.Environment.AmbientColor = Vector3F.One;
        _universe.EntityWorld.MainScene.Environment.AmbientIntensity = 0.1f;
        var sun = AddLight(LightType.Directional, WorldPosition.Zero);
        // Along the mirror, so what is before it and the picture in it are lit alike, and past the eye, so neither has
        // a highlight: that goes by where it is seen from.
        sun.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(new Vector3F(1, 0, 0), -2.2f).As<double>();
        AddBox(new Vector3<double>(0.1, 6, 6), new WorldPosition(0, 0, 0), Mirror());
        AddBox(new Vector3<double>(1, 1, 1), new WorldPosition(1.2, 0, 1), new Material
        {
            DiffuseColor = new Vector4F(0.5f, 0.3f, 0.15f, 1), Lighting = lighting, RoughnessFactor = 1
        });
        _processor.Display = ViewDisplay.Shaded;

        var picture = Draw(new WorldPosition(0.4, 0, -4), new WorldPosition(0.05, 0, 1),
            $"mirrors-beside-{isLinear}-{lighting}.png");

        var straight = MeanAround(picture, 0.78, 0.5);
        var mirrored = MeanAround(picture, 0.26, 0.5);
        Assert.That(straight.R, Is.InRange(80, 250), "lit by the sun, not by what lights all alone");
        Assert.That((int)mirrored.R, Is.EqualTo(straight.R).Within(6));
        Assert.That((int)mirrored.G, Is.EqualTo(straight.G).Within(6));
        Assert.That((int)mirrored.B, Is.EqualTo(straight.B).Within(6));
    }

    // Nothing but what a map gives gets into the mirror, so nothing of it goes round twice.
    private void MirrorByRays(bool isLinear = true)
    {
        var environment = _universe.EntityWorld.MainScene.Environment;
        environment.HasTracedReflections = true;
        environment.HighDynamicRange = isLinear;
        environment.AmbientIntensity = 0;
    }

    private static Material Glass(float rough) => new()
    {
        DiffuseColor = new Vector4F(1, 1, 1, 0.5f), AlphaMode = AlphaMode.Blend, Faces = MaterialFaces.Front,
        Lighting = LightingModel.PBR, MetallicFactor = 1, RoughnessFactor = rough
    };

    private void AddMirrorWall(Material material) =>
        AddBox(new Vector3<double>(4, 4, 0.1), new WorldPosition(0, 0, 1), material);

    private static byte[] HalfOf(byte[] picture, bool isRight) =>
        picture.Where((_, at) => at / 4 % Size >= Size / 2 == isRight).ToArray();

    // A wall and a box before it, lit from the mirror's side.
    private void AddBehindTheEye(LightingModel lighting)
    {
        AddBox(new Vector3<double>(12, 12, 0.1), new WorldPosition(0, 0, -12), Matt(lighting));
        var bright = Matt(lighting);
        bright.DiffuseColor = new Vector4F(0.6f, 0.2f, 0.05f, 1);
        AddBox(new Vector3<double>(1.5, 1.5, 0.6), new WorldPosition(-0.8, -0.8, -10), bright);
    }

    // The picture of the usual frame.
    private byte[] AssertMirroredAlike(string savedAs)
    {
        _processor.Display = ViewDisplay.RayTraced;
        var traced = Draw(MirrorEye, WorldPosition.Zero, savedAs + ".png", ClearFrames);
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(MirrorEye, WorldPosition.Zero, savedAs + "-usual.png");

        Assert.That(PixelsApart(shaded, new byte[shaded.Length], 40), Is.GreaterThan(Size * Size / 50), "seen");
        Assert.That(PixelsApart(traced, shaded, 20), Is.LessThan(Size * Size / 100), "all but the edges");
        return shaded;
    }
}
