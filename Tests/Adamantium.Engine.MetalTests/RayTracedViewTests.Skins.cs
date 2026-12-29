using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using Matrix4x4F = Adamantium.Mathematics.Matrix4x4<float>;
using Vector3F = Adamantium.Mathematics.Vector3<float>;
using Vector4F = Adamantium.Mathematics.Vector4<float>;

namespace Adamantium.Engine.MetalTests;

// Meshes their joints bend.
public partial class RayTracedViewTests
{
    // Normals and tangents have to go with the joint too.
    [Test]
    public void ATwistedCapsule_LooksAsTheUsualFrameLightsIt(
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting, [Values] bool mirrored)
    {
        _universe.EntityWorld.MainScene.Environment.HighDynamicRange = true;
        using var bumps = MakeTexture((column, row) => new Color(100 + 8 * column, 100 + 8 * row, 240, 255));
        CastByRaysAlone(AddSun());
        var capsule = AddCapsule(new Material
        {
            DiffuseColor = new Vector4F(0.8f, 0.5f, 0.2f, 1), Lighting = lighting, RoughnessFactor = 0.5f,
            NormalScale = 1, NormalTexture = bumps, Faces = MaterialFaces.Front
        }, out var joint);
        capsule.Transform.ScaleFactor = new Vector3F(mirrored ? -0.9f : 0.9f, 0.7f, 0.9f);
        // About its length and away from the sun: no shadow on itself, which only rays would find, is in sight.
        var angle = mirrored ? 0.8f : -0.8f;
        joint.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(new Vector3F(0, 1, 0), angle).As<double>();
        joint.Transform.ScaleFactor = new Vector3F(0.9f, 1, 0.6f);

        AssertLitAlike(new WorldPosition(0.5, -1.6, -1), $"rays-twisted-{lighting}-{mirrored}");
    }

    // One mesh, and each copy of it bent its own way.
    [Test]
    public void CopiesOfAMesh_StandEachInItsOwnPose()
    {
        foreach (var (across, angle) in new[] { (-1.0, 0.9f), (0.0, 0f), (1.0, -0.9f) })
        {
            var capsule = AddCapsule(Glowing(0, 1, 0), out var joint);
            capsule.Transform.Position = new WorldPosition(across, 0, 0);
            capsule.Transform.SetScaleFactor(0.6f);
            Bend(joint, angle);
        }

        AssertCoversAlike(new WorldPosition(0, 0, -4), "rays-poses");
    }

    [Test]
    public void AMovedJoint_StartsThePictureAnew_AndMovesTheMesh()
    {
        AddCapsule(Glowing(1, 0, 0), out var joint);
        var eye = new WorldPosition(0, 0, -4);
        Draw(eye, WorldPosition.Zero, frames: 10);
        var before = _processor.RayTracedFrames;
        RunFrame();
        Assert.That(_processor.RayTracedFrames, Is.EqualTo(before + 1), "standing still");

        AssertStartsAnew(() => Bend(joint, 1), "bent");
        AssertCoversAlike(eye, "rays-moved");

        // Bent while the view was drawn another way, which is how AssertCoversAlike left it.
        Bend(joint, -1);
        RunFrame();
        _processor.Display = ViewDisplay.RayTraced;
        AssertCoversAlike(eye, "rays-moved-back");
    }

    [Test]
    public void AMirror_ShowsABentMeshBehindTheEye()
    {
        AddBox(new Vector3<double>(4, 4, 0.1), new WorldPosition(0, 0, 1), Mirror());
        var capsule = AddCapsule(Glowing(1, 0, 0), out var joint);
        capsule.Transform.Position = new WorldPosition(0, 0, -9);
        capsule.Transform.SetScaleFactor(2);
        var eye = new WorldPosition(0, 0, -4);
        var straight = PixelsLike(Draw(eye, WorldPosition.Zero, "rays-mirror-straight.png", 16), IsRed, 0, 0.4);

        // About Z a quarter turn: from upright its half lies to one side.
        Bend(joint, MathF.PI / 2);
        var bent = Draw(eye, WorldPosition.Zero, "rays-mirror-bent.png", 16);

        var sides = PixelsLike(bent, IsRed, 0, 0.4) + PixelsLike(bent, IsRed, 0.6, 1);
        Assert.That(straight, Is.Zero);
        Assert.That(sides, Is.GreaterThan(200));
    }

    // Unbent, as the usual passes draw it: it has nothing to bend with.
    [Test]
    public void ASkinnedMesh_WithoutJoints_IsDrawnAsItWasBound([Values] bool hasSkin)
    {
        var capsule = AddCapsule(Glowing(0, 1, 0), out var joint);
        Bend(joint, 1);
        if (hasSkin)
        {
            capsule.GetComponent<Skin>().Skeleton = new Skeleton();
        }
        else
        {
            capsule.RemoveComponent<Skin>();
        }

        AssertCoversAlike(new WorldPosition(0, 0, -4), $"rays-unbent-{hasSkin}");
    }

    [Test]
    public void ABentMesh_TakenOutOfTheScene_IsSeenNoMore()
    {
        var capsule = AddCapsule(Glowing(0, 1, 0), out var joint);
        Bend(joint, 1);
        var eye = new WorldPosition(0, 0, -4);
        Assert.That(PixelsLike(Draw(eye, WorldPosition.Zero, frames: 8), IsGreen, 0, 1), Is.GreaterThan(1000));

        AddCapsule(Glowing(1, 0, 0), out _);
        _universe.EntityWorld.EntityManager.RemoveEntity(capsule);
        var after = Draw(eye, WorldPosition.Zero, "rays-taken-out.png", 8);
        Assert.That(_processor.RayTracedFrames, Is.GreaterThan(0));

        Assert.That(PixelsLike(after, IsGreen, 0, 1), Is.Zero);
        Assert.That(PixelsLike(after, IsRed, 0, 1), Is.GreaterThan(1000));
    }

    private static bool IsRed(Color color) => color is { R: > 200, G: < 50 };

    private static bool IsGreen(Color color) => color is { G: > 200, R: < 50 };

    private static void Bend(Entity joint, float angle) => joint.Transform.Rotation =
        Quaternion.CreateFromAxisAngle<float>(new Vector3F(0, 0, 1), angle).As<double>();

    // Two units high round its middle, the half above it going over from the capsule's own joint to the one given.
    private Entity AddCapsule(Material material, out Entity joint)
    {
        var mesh = new CapsuleShape { Tessellation = 48 }.Build().Clone();
        mesh.SetJointIndices(Array.ConvertAll(mesh.Points, _ => new Vector4F(0, 1, 0, 0)));
        mesh.SetJointWeights(Array.ConvertAll(mesh.Points, point =>
        {
            var carried = Math.Clamp(0.5f - (float)point.Y, 0, 1);
            return new Vector4F(1 - carried, carried, 0, 0);
        }));
        var capsule = new Entity(null, "Capsule");
        capsule.AddComponent(new MeshData { Mesh = mesh, RenderMode = MeshRenderMode.Skinned });
        capsule.AddComponent(material);
        var root = new Entity(capsule, "Root");
        joint = new Entity(root, "Joint");
        var skin = new Skin();
        skin.Joints.AddRange([root, joint]);
        skin.InverseBindMatrices.AddRange([Matrix4x4F.Identity, Matrix4x4F.Identity]);
        capsule.AddComponent(skin);
        _universe.EntityWorld.EntityManager.AddEntity(capsule, _universe.EntityWorld.MainScene);
        return capsule;
    }

    // Leaves the view drawn as usual.
    private void AssertCoversAlike(WorldPosition eye, string savedAs)
    {
        var traced = Draw(eye, WorldPosition.Zero, savedAs + ".png", 16);
        Assert.That(_processor.RayTracedFrames, Is.GreaterThan(0), "met by rays and not left to the usual passes");
        _processor.Display = ViewDisplay.Shaded;
        var shaded = Draw(eye, WorldPosition.Zero, savedAs + "-usual.png");

        var covered = PixelsApart(shaded, new byte[shaded.Length], 20);
        Assert.That(covered, Is.GreaterThan(Size * Size / 40), "something is drawn");
        Assert.That(PixelsApart(traced, shaded, 140), Is.LessThan(covered / 100), "all but the edges");
    }
}
