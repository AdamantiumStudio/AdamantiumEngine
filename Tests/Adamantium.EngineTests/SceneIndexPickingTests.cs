using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>Picking through the scene's index finds what a walk over every entity finds, with the camera away from the
/// world's origin, and follows what moves and what goes.</summary>
public class SceneIndexPickingTests
{
    private TestUniverse universe;
    private TestOutput output;
    private Camera camera;
    private TransformService transforms;
    private readonly List<Entity> cubes = [];

    [SetUp]
    public void BuildScene()
    {
        universe = new TestUniverse();
        universe.Satellites.Add<IUniverse>(universe);
        output = new TestOutput();
        universe.Add(output);
        var cameraEntity = new CameraTemplate().BuildEntity(null, "Camera", new WorldPosition(40, 3, -30), Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        camera = cameraEntity.GetComponent<Camera>();
        output.Camera = camera;
        universe.EntityWorld.EntityManager.AddEntity(cameraEntity);

        var random = new Random(3);
        cubes.Clear();
        for (int x = 0; x < 8; x++)
        {
            for (int y = 0; y < 6; y++)
            {
                var size = 0.5 + random.NextDouble() * 2;
                var cube = Cube($"Cube {x},{y}", new WorldPosition(30 + x * 3, y * 2.5 - 6, -10 + random.NextDouble() * 20), size);
                cube.Visible = random.Next(8) != 0;
                cube.IsEnabled = random.Next(8) != 0;
                universe.EntityWorld.EntityManager.AddEntity(cube);
                cubes.Add(cube);
            }
        }

        // One under another, so the index places a child by its parent's world.
        var parent = Cube("Parent", new WorldPosition(36, 0, -5), 1);
        var child = Cube("Child", new WorldPosition(0, 0, 4), 1.5, parent);
        universe.EntityWorld.EntityManager.AddEntity(parent);
        cubes.Add(parent);
        cubes.Add(child);

        transforms = new TransformService(universe.EntityWorld);
        transforms.Initialize();
        Frame();
    }

    // By less than its box in the index has to spare.
    [Test]
    public void AMeshsOwnBox_MovesHoweverLittleItDoes()
    {
        var index = universe.EntityWorld.MainScene.Index;
        var cube = cubes.Find(static one => one.Visible && one.IsEnabled);
        Assert.That(index.TryGetMeshBox(cube, out var before), Is.True);

        cube.Transform.Position += new Vector3<double>(0.01, 0, 0);
        Frame();

        Assert.That(index.TryGetMeshBox(cube, out var after), Is.True);
        Assert.That(after.Minimum.X - before.Minimum.X, Is.EqualTo(0.01).Within(1e-5));
    }

    [Test]
    public void TheIndex_FindsWhatTheWalkFinds()
    {
        var index = universe.EntityWorld.MainScene.Index;
        var hits = 0;
        for (int x = 0; x < 800; x += 37)
        {
            for (int y = 0; y < 600; y += 41)
            {
                var ray = PickRay.FromCamera(camera, new Vector2F(x, y));
                foreach (var withDisabled in new[] { false, true })
                {
                    var walked = Picking.Pick(universe.EntityWorld.MainScene.RootEntities, ray, PickMode.Triangles, withDisabled: withDisabled);
                    var indexed = Picking.PickMeshes(index, ray, withDisabled);

                    Assert.That(indexed.Entity, Is.SameAs(walked.Entity), $"pixel {x},{y}, disabled too: {withDisabled}");
                    Assert.That(indexed.Depth, Is.EqualTo(walked.Depth).Within(1e-3f));
                    hits += walked.IsHit ? 1 : 0;
                }
            }
        }

        Assert.That(hits, Is.GreaterThan(50), "too few rays met a cube to tell the two apart");
    }

    [Test]
    public void TheIndex_FollowsAMove_AndForgetsWhatWent()
    {
        var index = universe.EntityWorld.MainScene.Index;
        var cube = cubes.Find(c => c.Visible && c.IsEnabled && c.Owner == null);
        var target = new WorldPosition(40, 3, 10);
        var ray = PickRay.FromCamera(camera, PixelOf(target));
        var before = Picking.PickMeshes(index, ray);

        cube.Transform.Position = target;
        Frame();
        var moved = Picking.PickMeshes(index, ray);

        universe.EntityWorld.EntityManager.RemoveEntity(cube);
        Frame();
        var gone = Picking.PickMeshes(index, ray);

        Assert.Multiple(() =>
        {
            Assert.That(before.Entity, Is.Not.SameAs(cube));
            Assert.That(moved.Entity, Is.SameAs(cube));
            Assert.That(gone.Entity, Is.Not.SameAs(cube));
        });
    }

    // The shadows drawn every few frames alone are drawn anew by it.
    [Test]
    public void TheIndex_CountsWhatComesMovesAndGoes_AndNothingAtRest()
    {
        var index = universe.EntityWorld.MainScene.Index;
        Frame();
        Frame();
        var before = index.Changes;
        Frame();
        var atRest = index.Changes;

        var cube = Cube("Moved", new WorldPosition(36, 0, -5), 1);
        universe.EntityWorld.EntityManager.AddEntity(cube);
        Frame();
        var come = index.Changes;
        cube.Transform.Position = new WorldPosition(37, 0, -5);
        Frame();
        var moved = index.Changes;
        universe.EntityWorld.EntityManager.RemoveEntity(cube);
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(atRest, Is.EqualTo(before));
            Assert.That(come, Is.GreaterThan(atRest));
            Assert.That(moved, Is.GreaterThan(come));
            Assert.That(index.Changes, Is.GreaterThan(moved));
        });
    }

    private static Entity Cube(string name, WorldPosition at, double size, Entity owner = null)
    {
        var cube = new Entity(owner, name);
        cube.Transform.Position = at;
        cube.AddComponent(new MeshData { Mesh = Shapes.Cube.GenerateGeometry(GeometryType.Solid, size, size, size) });
        return cube;
    }

    private void Frame()
    {
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        output.Frame();
        camera.Update(new AppTime { FrameTime = 1.0 / 60 });
        transforms.Update(new AppTime());
    }

    private Vector2F PixelOf(WorldPosition world)
    {
        var inRender = world.OffsetFrom(camera.WorldPosition);
        var pixel = Vector3F.Project(inRender, 0, 0, camera.Width, camera.Height, 0, 1, camera.ViewMatrix * camera.ProjectionMatrix);
        return new Vector2F(pixel.X, pixel.Y);
    }
}
