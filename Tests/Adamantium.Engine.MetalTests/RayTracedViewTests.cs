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

/// <summary>A scene drawn by rays: lit as the usual frame lights it where light goes straight, and with what only rays
/// find - reflections, shadows, light from surface to surface.</summary>
[TestFixture]
public partial class RayTracedViewTests : DrawnSceneTests
{
    // Enough for the grain of a path a frame to sink below what the tests tell apart.
    private const int ClearFrames = 256;

    [SetUp]
    public void DrawByRays()
    {
        _processor.Display = ViewDisplay.RayTraced;
        Light(0);
    }

    [Test]
    public void AMirror_ShowsWhatIsBehindTheEye()
    {
        AddBox(new Vector3<double>(4, 4, 0.1), new WorldPosition(0, 0, 1), Mirror());
        var ball = Add(new SphereShape { Tessellation = 32 }, Glowing(1, 0, 0));
        ball.Transform.Position = new WorldPosition(0, 0, -9);
        ball.Transform.SetScaleFactor(3);
        var eye = new WorldPosition(0, 0, -4);

        var traced = Draw(eye, WorldPosition.Zero, "rays-mirror.png", 16);
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(eye, WorldPosition.Zero);

        Assert.That(ColorAt(traced, 0.5, 0.5), Is.EqualTo(new Color(255, 0, 0, 255)));
        Assert.That(ColorAt(traced, 0.3, 0.3), Is.EqualTo(new Color(0, 0, 0, 255)), "beside the ball");
        Assert.That(ColorAt(shaded, 0.5, 0.5).R, Is.LessThan(20));
    }

    // Round a white ball in white light all round it nothing is seen: it gives back all it gets.
    [Test]
    public void AWhiteBall_InWhiteLight_IsNeitherDarkerNorLighter(
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting,
        [Values(0, 1)] float metal, [Values(0, 0.4f, 1)] float rough)
    {
        Light(0.5f);
        Add(new SphereShape { Tessellation = 48 }, new Material
        {
            DiffuseColor = Vector4F.One, Lighting = lighting, MetallicFactor = metal, RoughnessFactor = rough
        });

        var picture = Draw(new WorldPosition(0, 0, -2), WorldPosition.Zero,
            $"rays-white-{lighting}-{metal}-{rough}.png", ClearFrames);

        // 0.5 as the picture holds it.
        foreach (var (across, down) in new[] { (0.5, 0.5), (0.4, 0.5), (0.5, 0.35), (0.62, 0.6) })
        {
            Assert.That((int)MeanAround(picture, across, down).G, Is.EqualTo(188).Within(6), $"at {across}, {down}");
        }
    }

    // One light and nothing for it to go on to: what is left is the straight light, as the usual passes reckon it.
    [Test]
    public void ABall_UnderTheSun_LooksAsTheUsualFrameLightsIt(
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting,
        [Values(CameraProjectionType.Perspective, CameraProjectionType.Ortho)] CameraProjectionType projection,
        [Values] bool mirrored)
    {
        // The simple model is lit in linear light only there.
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = true;
        CastByRaysAlone(AddSun());
        var ball = Add(new SphereShape { Tessellation = 96 }, new Material
        {
            DiffuseColor = new Vector4F(0.8f, 0.5f, 0.2f, 1), Lighting = lighting, RoughnessFactor = 0.4f,
            Faces = MaterialFaces.Front
        });
        // Mirrored, its triangles turn the other way.
        ball.Transform.ScaleFactor = new Vector3<float>(mirrored ? -1.3f : 1.3f, 1, 0.7f);
        if (projection == CameraProjectionType.Ortho)
        {
            _output.Camera.ShowProjectionAtOnce(projection, new Vector2<float>(200, 200));
        }

        AssertLitAlike(new WorldPosition(1.5, -2, -1.5), $"rays-sun-{lighting}-{projection}-{mirrored}");
    }

    // Their light falls off with the distance, and a spot's towards its edge.
    [Test]
    public void ABall_UnderALamp_LooksAsTheUsualFrameLightsIt([Values(LightType.Point, LightType.Spot)] LightType type)
    {
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = true;
        // Above the ball and beyond it, so a spot shines on it.
        var lamp = AddLight(type, new WorldPosition(0.2, -1.4, 0.8)).GetComponent<Light>();
        lamp.Range = 4;
        lamp.Intensity = 3;
        // Narrow enough for its edge to fall on the ball.
        lamp.OuterSpotAngle = 0.35f;
        CastByRaysAlone(lamp.Owner);
        Add(new SphereShape { Tessellation = 96 },
            new Material { Lighting = LightingModel.PBR, RoughnessFactor = 0.5f, Faces = MaterialFaces.Front });

        AssertLitAlike(new WorldPosition(1.2, -1.6, 1.2), $"rays-lamp-{type}");
    }

    [Test]
    public void AMirrorBall_ShowsATurnedSky_AsTheUsualFrameDoes()
    {
        using var cube = MakeCube();
        var sky = new Entity(null, "Sky");
        sky.AddComponent(new Skybox { Texture = cube });
        sky.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(new Vector3<float>(0.6f, 0.8f, 0), 1.1f).As<double>();
        _universe.EntityWorld.EntityManager.AddEntity(sky, _universe.EntityWorld.MainScene);
        Add(new SphereShape { Tessellation = 96 }, Mirror());

        AssertLitAlike(new WorldPosition(0.4, -0.7, -1.6), "rays-sky");
    }

    // The color, the bends of the normal, and how metallic and rough it is, from the same texels.
    [Test]
    public void ATexturedBall_LooksAsTheUsualFrameLightsIt([Values] bool turned,
        [Values(MaterialTexture.Albedo, MaterialTexture.Normal, MaterialTexture.MetallicRoughness)]
        MaterialTexture map)
    {
        using var picture = MakeTexture((column, row) => new Color(30 * column, 30 * row, 90, 255));
        using var bumps = MakeTexture((column, row) => new Color(100 + 8 * column, 100 + 8 * row, 240, 255));
        using var metalRough = MakeTexture((column, row) => new Color(0, 90 + 20 * column, 30 * row, 255));
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = true;
        CastByRaysAlone(AddSun());
        var ball = Add(new SphereShape { Tessellation = 96 }, new Material
        {
            Lighting = LightingModel.PBR, RoughnessFactor = 1, NormalScale = 1,
            MetallicFactor = map == MaterialTexture.MetallicRoughness ? 1 : 0,
            Texture = map == MaterialTexture.Albedo ? picture : null,
            NormalTexture = map == MaterialTexture.Normal ? bumps : null,
            MetallicRoughnessTexture = map == MaterialTexture.MetallicRoughness ? metalRough : null
        });
        ball.Transform.ScaleFactor = new Vector3<float>(turned ? -1 : 1, 1, 1);

        AssertLitAlike(new WorldPosition(1, -1.6, -0.8), $"rays-textured-{map}-{turned}");
    }

    // What a side not drawn leaves out, it leaves out for rays too, whichever way the copy is mirrored.
    [Test]
    public void AMesh_CoversWhatItDoesInTheUsualFrame_WhicheverOfItsFacesAreDrawn(
        [Values(MaterialFaces.Front, MaterialFaces.Back, MaterialFaces.Both)] MaterialFaces faces)
    {
        foreach (var side in new[] { -1, 1 })
        {
            var half = new Entity(null, "Half");
            half.AddComponent(new MeshData { Mesh = Slope() });
            half.AddComponent(new Material { Emission = Vector4F.One, Faces = faces });
            half.Transform.Position = new WorldPosition(side * 0.8, 0, 0);
            half.Transform.ScaleFactor = new Vector3<float>(side, 1, 1);
            _universe.EntityWorld.EntityManager.AddEntity(half, _universe.EntityWorld.MainScene);
        }

        var eye = new WorldPosition(0, 0, -3);
        var traced = Draw(eye, WorldPosition.Zero, $"rays-faces-{faces}.png", 16);
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(eye, WorldPosition.Zero, $"rays-faces-{faces}-usual.png");

        Assert.That(PixelsApart(traced, shaded, 140), Is.LessThan(20));
        Assert.That(PixelsApart(traced, new byte[traced.Length], 20) - PixelsApart(shaded, new byte[shaded.Length], 20),
            Is.InRange(-600, 600), "the pixels covered");
    }

    [Test]
    public void ARedWall_ColorsTheFloorBesideIt()
    {
        Light(0.5f);
        var white = new Vector4F(0.9f, 0.9f, 0.9f, 1);
        AddBox(new Vector3<double>(4, 0.1, 4), new WorldPosition(0, 1, 0), new Material { DiffuseColor = white });
        AddBox(new Vector3<double>(0.1, 2, 4), new WorldPosition(1, 0, 0),
            new Material { DiffuseColor = new Vector4F(0.9f, 0.05f, 0.05f, 1) });

        var picture = Draw(new WorldPosition(0, -2, -5), new WorldPosition(0, 1, 0), "rays-wall.png", ClearFrames);

        var beside = MeanAround(picture, 0.6, 0.5);
        var away = MeanAround(picture, 0.25, 0.5);
        Assert.That(beside.R - beside.B, Is.GreaterThan(15));
        Assert.That(away.R - away.B, Is.LessThan(beside.R - beside.B - 10));
    }

    [Test]
    public void ABox_ShadesTheFloor()
    {
        CastByRaysAlone(AddSun());
        AddBox(new Vector3<double>(6, 0.1, 6), new WorldPosition(0, 1, 0), new Material());
        AddBox(new Vector3<double>(1, 1, 1), new WorldPosition(0, 0, 0), new Material());
        var eye = new WorldPosition(3, -4, -3);

        var traced = Draw(eye, WorldPosition.Zero, "rays-shadow.png", 32);
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(eye, WorldPosition.Zero, "rays-shadow-usual.png");

        var shadow = 0;
        for (var at = 0; at < traced.Length; at += 4)
        {
            shadow += shaded[at + 1] > 80 && traced[at + 1] < shaded[at + 1] / 2 ? 1 : 0;
        }

        Assert.That(shadow, Is.InRange(Size * Size / 100, Size * Size / 4));
    }

    // Each frame adds to the picture while all is as it was, and any edit of what it shows starts it anew.
    [Test]
    public void ThePicture_IsStartedAnew_ByAnEdit_AndByNothingElse()
    {
        Light(0.5f);
        var sun = AddSun();
        var material = new Material();
        var ball = Add(new SphereShape(), material);
        var eye = new WorldPosition(0, 0, -3);
        Draw(eye, WorldPosition.Zero, frames: 10);
        var before = _processor.RayTracedFrames;
        Assert.That(before, Is.GreaterThan(4));
        RunFrame();
        Assert.That(_processor.RayTracedFrames, Is.EqualTo(before + 1));

        AssertStartsAnew(() => ball.Transform.Position = new WorldPosition(0.1, 0, 0), "the ball moved");
        AssertStartsAnew(() => material.DiffuseColor = new Vector4F(1, 0, 0, 1), "another color");
        AssertStartsAnew(() => material.Lighting = LightingModel.PBR, "another model");
        AssertStartsAnew(() => sun.GetComponent<Light>().Intensity = 2, "a brighter sun");
        AssertStartsAnew(() => sun.GetComponent<Light>().IsWithShadows = true, "the sun's shadows on");
        AssertStartsAnew(() => sun.GetComponent<Light>().IsWithShadows = false, "the sun's shadows off");
        AssertStartsAnew(() => Light(0.6f), "brighter surroundings");
        AssertStartsAnew(() => _output.Camera.Owner.Transform.Position = new WorldPosition(0, 0.1, -3), "the eye went");
        AssertStartsAnew(() => Add(new CubeShape(), new Material()), "another mesh");

        _processor.Display = ViewDisplay.Shaded;
        RunFrame();
        Assert.That(_processor.RayTracedFrames, Is.Zero);
        _processor.Display = ViewDisplay.RayTraced;
        RunFrame();
        Assert.That(_processor.RayTracedFrames, Is.EqualTo(1));
    }

    // Half of what is behind it, whether that is a mesh or the background.
    [Test]
    public void Glass_LetsThroughWhatIsBehindIt()
    {
        AddBox(new Vector3<double>(1, 1, 0.1), new WorldPosition(0.5, 0, 2), Glowing(0, 1, 0));
        AddBox(new Vector3<double>(2, 1, 0.1), new WorldPosition(0, 0, 0), new Material
        {
            AlphaMode = AlphaMode.Blend, DiffuseColor = new Vector4F(0, 0, 0, 0.5f), Faces = MaterialFaces.Front
        });
        _universe.EntityWorld.MainScene.Environment.BackgroundColor = new Vector3F(0, 0, 1);

        var picture = Draw(new WorldPosition(0, 0, -3), WorldPosition.Zero, "rays-glass.png", ClearFrames);

        var overBox = MeanAround(picture, 0.55, 0.5);
        var overBackground = MeanAround(picture, 0.4, 0.5);
        Assert.That((int)overBox.G, Is.EqualTo(188).Within(10), "half the box's light");
        Assert.That((int)overBox.B, Is.LessThan(10));
        Assert.That((int)overBackground.B, Is.InRange(100, 200), "half the background");
        Assert.That((int)overBackground.G, Is.LessThan(10));
    }

    // What the usual passes draw after - lines, the grid, terrain - is hidden by what the rays met, and hides nothing
    // nearer.
    [Test]
    public void WhatIsDrawnAfter_IsHiddenByWhatTheRaysMet()
    {
        AddBox(new Vector3<double>(1.5, 1.5, 0.1), new WorldPosition(0, 0, 0), Glowing(1, 0, 0));
        foreach (var (across, depth) in new[] { (-0.3, 1.0), (0.3, -0.5) })
        {
            var place = new WorldPosition(across, 0, depth);
            var strip = AddBox(new Vector3<double>(0.2, 0.2, 0.05), place, Glowing(0, 1, 0));
            // Its own depth order is unchanged, but rays leave such a mesh to the usual passes.
            strip.GetComponent<MeshData>().TopologyOverride = PrimitiveType.TriangleList;
        }

        var picture = Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero, "rays-depth.png", 16);

        Assert.That(PixelsLike(picture, color => color is { G: > 200, R: < 50 }, 0, 0.5), Is.Zero, "behind the box");
        Assert.That(PixelsLike(picture, color => color is { G: > 200, R: < 50 }, 0.5, 1), Is.GreaterThan(200),
            "before it");
    }

    private void AssertStartsAnew(Action edit, string what)
    {
        for (var frame = 0; frame < 6; frame++)
        {
            RunFrame();
        }

        var before = _processor.RayTracedFrames;
        edit();
        for (var frame = 0; frame < 3; frame++)
        {
            RunFrame();
        }

        Assert.That(_processor.RayTracedFrames, Is.InRange(1, 3), what);
        Assert.That(before, Is.GreaterThanOrEqualTo(4), what);
    }

    private void AssertLitAlike(WorldPosition eye, string savedAs)
    {
        var traced = Draw(eye, WorldPosition.Zero, savedAs + ".png", 64);
        Assert.That(_processor.RayTracedFrames, Is.GreaterThan(0), "met by rays and not left to the usual passes");
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(eye, WorldPosition.Zero, savedAs + "-usual.png");

        var covered = PixelsApart(shaded, new byte[shaded.Length], 20);
        Assert.That(covered, Is.GreaterThan(Size * Size / 20), "something is drawn");
        Assert.That(PixelsApart(traced, shaded, 5), Is.LessThan(covered / 25), "all but the edges");
    }

    // Has the light cast shadows, and the usual frame leave them out: what shades itself by rays shows beside it.
    private void CastByRaysAlone(Entity light)
    {
        light.GetComponent<Light>().IsWithShadows = true;
        _processor.CastsShadows = false;
    }

    private void Light(float intensity)
    {
        var environment = _universe.EntityWorld.MainScene.Environment;
        environment.AmbientColor = Vector3F.One;
        environment.AmbientIntensity = intensity;
        environment.BackgroundColor = Vector3F.Zero;
    }

    private Entity AddBox(Vector3<double> size, WorldPosition position, Material material)
    {
        var box = Add(new CubeShape { Size = size }, material);
        box.Transform.Position = position;
        return box;
    }

    private static Material Mirror() => new()
    {
        DiffuseColor = Vector4F.One, Lighting = LightingModel.PBR, MetallicFactor = 1, RoughnessFactor = 0
    };

    private static Material Glowing(float red, float green, float blue) => new()
    {
        DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(red, green, blue, 1)
    };

    // Two triangles of a roof: one side of each is turned to the eye.
    private static Mesh Slope() => new Mesh()
        .SetPoints([
            new Vector3<double>(-0.5, -0.5, 0), new Vector3<double>(0.5, -0.5, 0), new Vector3<double>(0.5, 0, 0),
            new Vector3<double>(-0.5, 0.1, 0), new Vector3<double>(0.5, 0.5, 0), new Vector3<double>(0.5, 0.1, 0)
        ])
        .SetIndices([0, 1, 2, 3, 4, 5]);

    private static Color ColorAt(byte[] picture, double across, double down)
    {
        var at = 4 * ((int)(down * Size) * (int)Size + (int)(across * Size));
        return new Color(picture[at], picture[at + 1], picture[at + 2], picture[at + 3]);
    }

    private static Color MeanAround(byte[] picture, double across, double down)
    {
        const int reach = 4;
        Span<int> sums = stackalloc int[4];
        for (var row = -reach; row <= reach; row++)
        {
            for (var column = -reach; column <= reach; column++)
            {
                var at = 4 * (((int)(down * Size) + row) * (int)Size + (int)(across * Size) + column);
                for (var channel = 0; channel < 4; channel++)
                {
                    sums[channel] += picture[at + channel];
                }
            }
        }

        const int count = (2 * reach + 1) * (2 * reach + 1);
        return new Color(sums[0] / count, sums[1] / count, sums[2] / count, sums[3] / count);
    }

    private static int PixelsApart(byte[] one, byte[] other, int within)
    {
        var apart = 0;
        for (var at = 0; at < one.Length; at += 4)
        {
            apart += Math.Abs(one[at] - other[at]) > within || Math.Abs(one[at + 1] - other[at + 1]) > within
                     || Math.Abs(one[at + 2] - other[at + 2]) > within
                ? 1
                : 0;
        }

        return apart;
    }

    private static int PixelsLike(byte[] picture, Predicate<Color> isLike, double from, double to)
    {
        var count = 0;
        for (var at = 0; at < picture.Length; at += 4)
        {
            var across = at / 4 % Size / (double)Size;
            count += across >= from && across < to
                     && isLike(new Color(picture[at], picture[at + 1], picture[at + 2], picture[at + 3]))
                ? 1
                : 0;
        }

        return count;
    }
}
