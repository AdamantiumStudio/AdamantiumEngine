using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;
using CameraType = Adamantium.Graphics.Core.CameraType;

namespace Adamantium.EngineTests;

/// <summary>A scene put into a world and written back from it is the scene it was: models by their assets and where
/// they stand, nothing of their parts; lights, cameras and spawn points whole; the game's components with their data,
/// those whose code is not loaded as they were; the editor's own cameras left out.</summary>
[TestFixture]
public class SceneBuilderTests
{
    private const string RobotAsset = "Models/Robot/robot.glb";
    private const string MissingAsset = "Models/Gone/gone.fbx";

    private TestUniverse universe;
    private CountingAssets assets;

    [SetUp]
    public void SetUp()
    {
        universe = new TestUniverse();
        universe.Satellites.Add<IUniverse>(universe);
        assets = new CountingAssets();
        assets.Assets[RobotAsset] = Robot();
    }

    private static SceneData Robot()
    {
        var scene = new SceneData { Name = "robot.glb", Source = RobotAsset };
        scene.Models = scene.CreateMesh(null, "", "Robot");
        var body = scene.CreateMesh(scene.Models, "body", "Body");
        body.Meshes.Add(new Mesh(PrimitiveType.TriangleList).SetPoints(
            [new Vector3<double>(-1, -1, -1), new Vector3<double>(1, 1, 1)]));
        return scene;
    }

    private static SceneFile Sample()
    {
        var scene = new SceneFile();
        scene.Models.Add(new SceneModel
        {
            Uid = 1, Name = "Robot A", Asset = RobotAsset, Position = new WorldPosition(4, 0, -2),
            Rotation = new Quaternion<double>(0, 0.7071068, 0, 0.7071068), Scale = new Vector3F(2, 2, 2)
        });
        scene.Models.Add(new SceneModel { Uid = 2, Name = "Robot B", Asset = RobotAsset,
            Position = new WorldPosition(-4, 0, 0) });
        scene.Lights.Add(new SceneLight
        {
            Uid = 10, Name = "Lamp", Type = LightType.Spot, Parent = 1, Position = new WorldPosition(0, 3, 0),
            IsLightEnabled = false,
            Color = new Vector3F(1, 0.5f, 0.25f), Intensity = 3, Range = 15, InnerSpotAngle = 20, OuterSpotAngle = 35,
            Shadows = true, SourceRadius = 0.2f, SourceAngle = 2
        });
        scene.Cameras.Add(new SceneCamera
        {
            Uid = 20, Name = "Intro", Position = new WorldPosition(10, 4, 10), FieldOfView = 50, Near = 0.5f,
            Far = 900, Type = CameraType.ThirdPersonFree, Rotation = new Quaternion<double>(0, 0.47942555, 0, 0.87758255)
        });
        scene.Markers.Add(new SceneMarker { Uid = 40, Name = "Props",
            Kind = SceneMarkerKind.Group, Position = new WorldPosition(100, 0, 0) });
        var crate = new SceneShape
        {
            Uid = 50, Name = "Crate", Type = typeof(CubeShape).FullName,
                Parent = 40, Position = new WorldPosition(1, 0, 0),
            Color = new Vector4F(0.5f, 0.25f, 0, 1), Scale = new Vector3F(2, 2, 2)
        };
        crate.Values.Add(new SceneValue(nameof(CubeShape.Size), "1, 0.5, 1"));
        scene.Shapes.Add(crate);
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 30, Name = "Start", Position = new WorldPosition(0, 0, 5) });
        var patrol = new SceneComponent { On = 1, Type = typeof(Patrol).FullName };
        patrol.Values.Add(new SceneValue(nameof(Patrol.Speed), "2.5"));
        patrol.Values.Add(new SceneValue(nameof(Patrol.Route), "A, B"));
        patrol.Values.Add(new SceneValue(nameof(Patrol.Goal), "1, 2, 3"));
        patrol.Values.Add(new SceneValue(nameof(Patrol.Post), "1000000000.001, 0, 2"));
        patrol.Values.Add(new SceneValue(nameof(Patrol.Mode), nameof(PatrolMode.Loop)));
        scene.Components.Add(patrol);
        var unloaded = new SceneComponent { On = 30, Type = "SomeMod.Unknown" };
        unloaded.Values.Add(new SceneValue("Glow", "0, 1, 0"));
        scene.Components.Add(unloaded);
        return scene;
    }

    private async Task<IReadOnlyList<Entity>> Build(SceneFile scene)
    {
        var entities = await new SceneBuilder(universe.EntityWorld.MainScene, assets).Build(scene);
        universe.EntityWorld.ForceUpdate();
        return entities;
    }

    // The scene's frame is built into it and written back; a scene as a new one writes no section, and a file without one
    // sets it back to the defaults.
    [Test]
    public async Task TheEnvironment_IsBuiltIntoTheScene_AndWrittenBack()
    {
        var scene = new SceneFile
        {
            Environment = new SceneEnvironmentEntry
            {
                Time = 36.5, TimeSpeed = 1000, HighDynamicRange = true, Exposure = -1, Glow = 0.1f,
                HasTracedReflections = true
            }
        };
        await Build(scene);
        var environment = universe.EntityWorld.MainScene.Environment;
        var hadReflections = environment.HasTracedReflections;

        var back = SceneCapture.Capture(universe.EntityWorld.MainScene).Environment;
        var built = (environment.HighDynamicRange, environment.Exposure, environment.Glow);
        var time = (environment.Time, environment.TimeSpeed);
        await Build(new SceneFile());

        Assert.Multiple(() =>
        {
            Assert.That(built, Is.EqualTo((true, -1f, 0.1f)));
            Assert.That(time, Is.EqualTo((36.5, 1000d)));
            Assert.That(back, Is.EqualTo(scene.Environment));
            Assert.That(hadReflections, Is.True);
            Assert.That(environment.HighDynamicRange, Is.False, "a file without the section");
            Assert.That(environment.HasTracedReflections, Is.False, "a file without the section");
            Assert.That((environment.Time, environment.TimeSpeed), Is.EqualTo((0d, 60d)), "a file without the section");
            Assert.That(SceneCapture.Capture(universe.EntityWorld.MainScene).Environment, Is.Null);
        });
    }

    // The HUD a scene's file names is the scene's, and written back; a file naming none takes it away.
    [Test]
    public async Task TheScenesHud_IsBuiltIntoTheScene_AndWrittenBack()
    {
        await Build(new SceneFile { Hud = "Drive.GameHud" });
        var built = universe.EntityWorld.MainScene.Hud;
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene).Hud;
        await Build(new SceneFile());

        Assert.Multiple(() =>
        {
            Assert.That(built, Is.EqualTo("Drive.GameHud"));
            Assert.That(back, Is.EqualTo("Drive.GameHud"));
            Assert.That(universe.EntityWorld.MainScene.Hud, Is.Null, "a file naming none");
        });
    }

    // A skybox is saved on its entity as the components a scene keeps by type are - its asset, strength and turn - and
    // built back so, its entity shown as a skybox; the builder loads none of its cube, which what draws it loads.
    [Test]
    public async Task ASkybox_IsWrittenAndBuiltBack_WithoutLoadingItsCube()
    {
        var entity = new Entity(null, "Sky");
        entity.AddComponent(new Marker());
        entity.AddComponent(new Skybox { TexturePath = "Skyboxes/Studio.dds", Strength = 2 });
        entity.Transform.Rotation = Quaternion.CreateFromAxisAngle<double>(Vector3<double>.UnitY, 1);
        universe.EntityWorld.EntityManager.AddEntity(entity, universe.EntityWorld.MainScene);
        universe.EntityWorld.ForceUpdate();
        var file = SceneCapture.Capture(universe.EntityWorld.MainScene);
        universe.EntityWorld.EntityManager.RemoveEntity(entity);
        universe.EntityWorld.ForceUpdate();

        var built = (await Build(file)).Single();
        var skybox = built.GetComponent<Skybox>();

        Assert.Multiple(() =>
        {
            Assert.That(skybox, Is.Not.Null);
            Assert.That(skybox?.TexturePath, Is.EqualTo("Skyboxes/Studio.dds"));
            Assert.That(skybox?.Strength, Is.EqualTo(2f));
            Assert.That(skybox?.Texture, Is.Null, "no cube loaded by the builder");
            Assert.That(built.Transform.Rotation, Is.EqualTo(entity.Transform.Rotation));
            Assert.That(built.IconKey, Is.EqualTo(EntityIconKeys.Skybox));
            Assert.That(assets.Loads, Is.Empty);
        });
    }

    // An environment capture is saved on its entity with its box, blend band, resolution and range, and built back so,
    // its entity shown as a capture; nothing it captured is saved.
    [Test]
    public async Task AnEnvironmentCapture_IsWrittenAndBuiltBack_WithoutItsCubes()
    {
        var entity = new Entity(null, "Room light");
        entity.AddComponent(new Marker());
        entity.AddComponent(new EnvironmentCapture
        {
            Size = new Vector3F(6f, 3f, 4f), BlendDistance = 0.5f, Resolution = 256, Range = 25f
        });
        universe.EntityWorld.EntityManager.AddEntity(entity, universe.EntityWorld.MainScene);
        universe.EntityWorld.ForceUpdate();
        var file = SceneCapture.Capture(universe.EntityWorld.MainScene);
        universe.EntityWorld.EntityManager.RemoveEntity(entity);
        universe.EntityWorld.ForceUpdate();

        var built = (await Build(file)).Single();
        var capture = built.GetComponent<EnvironmentCapture>();

        Assert.Multiple(() =>
        {
            Assert.That(capture, Is.Not.Null);
            Assert.That(capture?.Size, Is.EqualTo(new Vector3F(6f, 3f, 4f)));
            Assert.That(capture?.BlendDistance, Is.EqualTo(0.5f));
            Assert.That(capture?.Resolution, Is.EqualTo(256u));
            Assert.That(capture?.Range, Is.EqualTo(25f));
            Assert.That(capture?.Reflection, Is.Null, "no cube saved");
            Assert.That(built.IconKey, Is.EqualTo(EntityIconKeys.EnvironmentCapture));
        });
    }

    // A capture is asked for again by Capture, and by a change of its range or resolution, not of its box or blend band,
    // which light with the cube it has.
    [Test]
    public void AnEnvironmentCapture_IsAskedForAgain_ByWhatChangesItsCube()
    {
        var capture = new EnvironmentCapture();
        var asked = capture.CaptureRequests;
        capture.Size = new Vector3F(2f);
        capture.BlendDistance = 0.2f;
        Assert.That(capture.CaptureRequests, Is.EqualTo(asked), "the box and its band");
        capture.Capture();
        Assert.That(capture.CaptureRequests, Is.EqualTo(asked + 1), "asked for");
        capture.Range = 3f;
        Assert.That(capture.CaptureRequests, Is.EqualTo(asked + 2), "its range");
        capture.Resolution = 64;
        Assert.That(capture.CaptureRequests, Is.EqualTo(asked + 3), "its resolution");
    }

    // A masked shape's material takes how its alpha counts and its cutoff, and is written back with them.
    [Test]
    public async Task AShapesAlphaMode_GoesToItsMaterial_AndBack()
    {
        var scene = new SceneFile();
        scene.Shapes.Add(new SceneShape
        {
            Uid = 51, Name = "Masked", Type = typeof(SphereShape).FullName, Color = new Vector4F(1, 1, 1, 0.3f),
            AlphaMode = AlphaMode.Mask, AlphaCutoff = 0.8f, Faces = MaterialFaces.Front
        });
        var masked = (await Build(scene)).Single();

        var back = SceneCapture.Capture(universe.EntityWorld.MainScene).Shapes.Single();

        Assert.Multiple(() =>
        {
            var material = masked.GetComponent<Material>();
            Assert.That((material.AlphaMode, material.AlphaCutoff), Is.EqualTo((AlphaMode.Mask, 0.8f)));
            Assert.That((back.AlphaMode, back.AlphaCutoff), Is.EqualTo((AlphaMode.Mask, 0.8f)));
            Assert.That((material.Faces, back.Faces), Is.EqualTo((MaterialFaces.Front, MaterialFaces.Front)));
        });
    }

    // A physically lit shape's material takes its metalness and roughness, and is written back with them.
    [Test]
    public async Task AShapesLighting_GoesToItsMaterial_AndBack()
    {
        var scene = new SceneFile();
        scene.Shapes.Add(new SceneShape
        {
            Uid = 51, Name = "Mirror", Type = typeof(SphereShape).FullName, Lighting = LightingModel.PBR,
            Metalness = 1, Roughness = 0.1f
        });
        var mirror = (await Build(scene)).Single();

        var back = SceneCapture.Capture(universe.EntityWorld.MainScene).Shapes.Single();

        Assert.Multiple(() =>
        {
            var material = mirror.GetComponent<Material>();
            Assert.That((material.Lighting, material.MetallicFactor, material.RoughnessFactor),
                Is.EqualTo((LightingModel.PBR, 1f, 0.1f)));
            Assert.That((back.Lighting, back.Metalness, back.Roughness), Is.EqualTo((LightingModel.PBR, 1f, 0.1f)));
        });
    }

    // A body and a collider of an entry are put on its entity over what its kind makes - a shape's template box - and
    // written back; a collider as the kind makes it, and a model's root's, are not written.
    [Test]
    public async Task ABodyAndACollider_AreBuiltOverWhatTheKindMakes_AndWrittenBack()
    {
        var scene = Sample();
        scene.Shapes[0].Body = new SceneBody { Kind = Adamantium.DarkMatter.BodyKind.Dynamic, Mass = 2 };
        scene.Shapes[0].Collider = new SceneCollider { Kind = ColliderKind.Sphere };
        scene.Models[0].Body = new SceneBody { Kind = Adamantium.DarkMatter.BodyKind.Static };
        var bare = new SceneShape
        {
            Uid = 52, Name = "Bare", Type = typeof(CubeShape).FullName, Collider = new SceneCollider { Kind = ColliderKind.None }
        };
        var plain = new SceneShape { Uid = 53, Name = "Plain", Type = typeof(CubeShape).FullName };
        scene.Shapes.Add(bare);
        scene.Shapes.Add(plain);
        var entities = await Build(scene);

        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);
        Entity Named(string name) => entities.SelectMany(Everything).First(entity => entity.Name == name);

        Assert.Multiple(() =>
        {
            var crate = Named("Crate");
            Assert.That(crate.GetComponent<RigidBody>() is { Kind: Adamantium.DarkMatter.BodyKind.Dynamic, Mass: 2 }, Is.True);
            Assert.That(crate.GetComponents<Collider>().Select(collider => collider.GetType()),
                Is.EqualTo(new[] { typeof(SphereCollider) }), "the template's box replaced");
            Assert.That(Named("Bare").GetComponents<Collider>(), Is.Empty);
            Assert.That(Named("Plain").GetComponent<Collider>(), Is.TypeOf<BoxCollider>(), "the template's own");
            Assert.That(Named("Robot A").GetComponent<RigidBody>()?.Kind, Is.EqualTo(Adamantium.DarkMatter.BodyKind.Static));

            var crateBack = back.Shapes.Single(shape => shape.Name == "Crate");
            Assert.That((crateBack.Body?.Kind, crateBack.Body?.Mass), Is.EqualTo((Adamantium.DarkMatter.BodyKind.Dynamic, 2f)));
            Assert.That(crateBack.Collider?.Kind, Is.EqualTo(ColliderKind.Sphere));
            Assert.That(back.Shapes.Single(shape => shape.Name == "Bare").Collider?.Kind, Is.EqualTo(ColliderKind.None));
            Assert.That(back.Shapes.Single(shape => shape.Name == "Plain").Collider, Is.Null, "as its template makes it");
            Assert.That(back.Shapes.Single(shape => shape.Name == "Plain").Body, Is.Null);
            var robot = back.Models.Single(model => model.Name == "Robot A");
            Assert.That(robot.Body?.Kind, Is.EqualTo(Adamantium.DarkMatter.BodyKind.Static));
            Assert.That(robot.Collider, Is.Null, "a model's root takes its collider from its parts");
            Assert.That(back.Markers.Single().Collider, Is.Null);
        });
    }

    private static IEnumerable<Entity> Everything(Entity root)
    {
        var walk = new Stack<Entity>();
        walk.Push(root);
        while (walk.TryPop(out var entity))
        {
            yield return entity;
            foreach (var under in entity.Dependencies)
            {
                walk.Push(under);
            }
        }
    }

    // A disabled entry - a model's root, a camera - is built disabled and written back so; the others stay enabled.
    [Test]
    public async Task ADisabledEntry_IsBuiltDisabled_AndWrittenBackSo()
    {
        var scene = Sample();
        scene.Models[1].IsEnabled = false;
        scene.Cameras[0].IsEnabled = false;
        scene.Markers[0].IsEnabled = false;
        scene.Shapes[0].IsEnabled = false;
        scene.SpawnPoints[0].IsEnabled = false;
        var entities = await Build(scene);

        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.Multiple(() =>
        {
            Assert.That(entities.Single(entity => entity.Name == "Robot B").IsEnabled, Is.False);
            Assert.That(entities.Single(entity => entity.Name == "Intro").IsEnabled, Is.False);
            Assert.That(entities.Single(entity => entity.Name == "Robot A").IsEnabled, Is.True);
            Assert.That(back.Models.Select(model => model.IsEnabled), Is.EqualTo(new[] { true, false }));
            Assert.That(back.Cameras.Single().IsEnabled, Is.False);
            Assert.That(back.Lights.Single().IsEnabled, Is.True);
            Assert.That(back.Markers.Single().IsEnabled, Is.False);
            Assert.That(back.Shapes.Single().IsEnabled, Is.False);
            Assert.That(back.SpawnPoints.Single().IsEnabled, Is.False);
        });
    }

    // Built into a scene of its own, a file stands there alone, and is written back with that scene's id.
    [Test]
    public async Task ASceneBuiltIntoAnotherScene_StandsThereAlone_AndIsWrittenWithItsId()
    {
        var arena = universe.EntityWorld.CreateScene("Arena", 0xA4E7A);
        await new SceneBuilder(arena, assets).Build(Sample());
        universe.EntityWorld.ForceUpdate();

        var back = SceneCapture.Capture(arena);

        Assert.Multiple(() =>
        {
            Assert.That(back.Uid, Is.EqualTo((UInt128)0xA4E7A));
            Assert.That(back.Models.Select(model => model.Name), Is.EqualTo(new[] { "Robot A", "Robot B" }));
            Assert.That(universe.EntityWorld.MainScene.RootEntities, Is.Empty);
            Assert.That(SceneCapture.Capture(universe.EntityWorld.MainScene).Models, Is.Empty);
        });
    }

    [Test]
    public async Task AScene_PutInAWorldAndWrittenBack_IsTheSceneItWas()
    {
        await Build(Sample());

        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.Multiple(() =>
        {
            Assert.That(back.Models.Select(model => (model.Uid, model.Name, model.Asset)),
                Is.EqualTo(new[] { ((UInt128)1, "Robot A", RobotAsset), ((UInt128)2, "Robot B", RobotAsset) }));
            var robot = back.Models[0];
            Assert.That(robot.Position, Is.EqualTo(new WorldPosition(4, 0, -2)));
            Assert.That(robot.Rotation, Is.EqualTo(Quaternion<double>.Normalize(new Quaternion<double>(0, 0.7071068, 0, 0.7071068))));
            Assert.That(robot.Scale, Is.EqualTo(new Vector3F(2, 2, 2)));

            var lamp = back.Lights.Single();
            Assert.That((lamp.Uid, lamp.Parent, lamp.Type), Is.EqualTo(((UInt128)10, (UInt128?)1, LightType.Spot)));
            Assert.That((lamp.IsLightEnabled, lamp.IsEnabled), Is.EqualTo((false, true)));
            Assert.That(lamp.Position, Is.EqualTo(new WorldPosition(0, 3, 0)));
            Assert.That(lamp.Color, Is.EqualTo(new Vector3F(1, 0.5f, 0.25f)));
            Assert.That((lamp.Intensity, lamp.Range, lamp.Shadows), Is.EqualTo((3f, 15f, true)));
            Assert.That(lamp.InnerSpotAngle, Is.EqualTo(20).Within(1e-4));
            Assert.That(lamp.OuterSpotAngle, Is.EqualTo(35).Within(1e-4));
            Assert.That(lamp.SourceRadius, Is.EqualTo(0.2f));
            Assert.That(lamp.SourceAngle, Is.EqualTo(2).Within(1e-4));

            var intro = back.Cameras.Single();
            Assert.That((intro.Uid, intro.Name, intro.Type), Is.EqualTo(((UInt128)20, "Intro", CameraType.ThirdPersonFree)));
            Assert.That(intro.Rotation, Is.EqualTo(new QuaternionF(0, 0.47942555f, 0, 0.87758255f).As<double>()), "a camera turns in float");

            var props = back.Markers.Single();
            Assert.That((props.Uid, props.Kind, props.Position), Is.EqualTo(
                ((UInt128)40, SceneMarkerKind.Group, new WorldPosition(100, 0, 0))));
            var crate = back.Shapes.Single();
            Assert.That((crate.Uid, crate.Parent, crate.Type), Is.EqualTo(((UInt128)50, (UInt128?)40, typeof(CubeShape).FullName)));
            Assert.That((crate.Position, crate.Scale, crate.Color),
                Is.EqualTo((new WorldPosition(1, 0, 0), new Vector3F(2, 2, 2), new Vector4F(0.5f, 0.25f, 0, 1))));
            Assert.That(crate.Values, Does.Contain(new SceneValue(nameof(CubeShape.Size), "1, 0.5, 1")));
            Assert.That((intro.FieldOfView, intro.Near, intro.Far), Is.EqualTo((50f, 0.5f, 900f)));
            Assert.That(intro.Position, Is.EqualTo(new WorldPosition(10, 4, 10)));

            Assert.That(back.SpawnPoints.Single().Position, Is.EqualTo(new WorldPosition(0, 0, 5)));

            var patrol = back.Components.Single(entry => entry.Type == typeof(Patrol).FullName);
            Assert.That(patrol.On, Is.EqualTo((UInt128)1));
            Assert.That(patrol.Values, Is.EquivalentTo(new[]
            {
                new SceneValue(nameof(Patrol.Speed), "2.5"), new SceneValue(nameof(Patrol.Route), "A, B"),
                new SceneValue(nameof(Patrol.Goal), "1, 2, 3"), new SceneValue(nameof(Patrol.Post), "1000000000.001, 0, 2"),
                new SceneValue(nameof(Patrol.Mode), "Loop")
            }));

            var unloaded = back.Components.Single(entry => entry.Type == "SomeMod.Unknown");
            Assert.That((unloaded.On, unloaded.Values.Single()), Is.EqualTo(((UInt128)30, new SceneValue("Glow", "0, 1, 0"))));
        });
    }

    [Test]
    public async Task EachModel_IsLoadedOnce_HoweverManyTimesItStandsInTheScene()
    {
        var entities = await Build(Sample());

        Assert.Multiple(() =>
        {
            Assert.That(assets.Loads[RobotAsset], Is.EqualTo(1));
            Assert.That(entities[0].Dependencies.Select(part => part.Name), Does.Contain("Body"));
            Assert.That(entities[1].Dependencies.Select(part => part.Name), Does.Contain("Body"));
        });
    }

    [Test]
    public async Task TheGamesComponent_GetsItsDataFromTheScene()
    {
        var entities = await Build(Sample());

        var patrol = entities[0].GetComponent<Patrol>();
        Assert.Multiple(() =>
        {
            Assert.That(patrol.Speed, Is.EqualTo(2.5));
            Assert.That(patrol.Route, Is.EqualTo("A, B"));
            Assert.That(patrol.Goal, Is.EqualTo(new Vector3F(1, 2, 3)));
            // Read exactly - a double literal of it would be 47 nm off.
            Assert.That(patrol.Post, Is.EqualTo(
                WorldPosition.FromNanometers(1_000_000_000_001_000_000, 0, 2_000_000_000)));
            Assert.That(patrol.Mode, Is.EqualTo(PatrolMode.Loop));
        });
    }

    [Test]
    public async Task AModelThatDoesNotLoad_StaysNamingItsAsset_AndTheRestOfTheSceneIsBuilt()
    {
        var scene = Sample();
        scene.Models.Add(new SceneModel { Uid = 3, Name = "Gone", Asset = MissingAsset,
            Position = new WorldPosition(1, 2, 3) });

        await Build(scene);
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        var gone = back.Models.Single(model => model.Uid == 3);
        Assert.Multiple(() =>
        {
            Assert.That((gone.Name, gone.Asset), Is.EqualTo(("Gone", MissingAsset)));
            Assert.That(gone.Position, Is.EqualTo(new WorldPosition(1, 2, 3)));
            Assert.That(back.Models, Has.Count.EqualTo(3));
        });
    }

    [Test]
    public async Task TheCameraAnOutputOwns_IsTheEditorsView_AndIsLeftOut()
    {
        var output = new OffscreenOutput(4, 4);
        var view = new Entity(null, "Main camera for the view");
        var camera = new Camera(Vector3<double>.ForwardLH, -Vector3<double>.Up, 45, 4, 4, 0.1f, 100);
        view.AddComponent(camera);
        output.OwnCamera = camera;
        universe.Add(output);
        universe.EntityWorld.EntityManager.AddEntity(view);

        await Build(Sample());
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.That(back.Cameras.Select(each => each.Name), Is.EqualTo(new[] { "Intro" }));
    }

    // A view gone takes its own camera out only with the next frame - a frame that does not come while no view is
    // shown, as when the scene's tab is behind another: until then the camera is no output's and still stands there.
    [Test]
    public async Task WhatWasTakenOut_IsNotWritten_ThoughItLeavesOnlyWithTheNextFrame()
    {
        var entities = await Build(Sample());
        var view = new Entity(null, "Main camera for a view gone");
        view.AddComponent(new Camera(Vector3<double>.ForwardLH, -Vector3<double>.Up, 45, 4, 4, 0.1f, 100));
        universe.EntityWorld.EntityManager.AddEntity(view);
        universe.EntityWorld.ForceUpdate();

        universe.EntityWorld.EntityManager.RemoveEntity(view);
        universe.EntityWorld.EntityManager.RemoveEntity(entities.Single(entity => entity.Name == "Props"));
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.Multiple(() =>
        {
            Assert.That(universe.EntityWorld.MainScene.RootEntities, Does.Contain(view));
            Assert.That(back.Cameras.Select(each => each.Name), Is.EqualTo(new[] { "Intro" }));
            Assert.That(back.Markers, Is.Empty);
            Assert.That(back.Shapes, Is.Empty, "what stands in what was taken out goes with it");
        });
    }

    // What is copied out of a scene and added to it again stands beside the original, moved, under ids of its own.
    [Test]
    public async Task WhatIsCopiedOutOfAScene_IsAddedBesideIt_UnderIdsOfItsOwn()
    {
        var scene = Sample();
        scene.Environment = new SceneEnvironmentEntry { Exposure = -1 };
        scene.Markers[0].Joints = [new SceneJoint { Kind = Adamantium.DarkMatter.JointKind.Fixed, Connected = 50 }];
        var entities = await Build(scene);
        var robot = entities.Single(entity => entity.Name == "Robot A");
        var props = entities.Single(entity => entity.Name == "Props");
        var crate = entities.Single(entity => entity.Name == "Crate");
        var builder = new SceneBuilder(universe.EntityWorld.MainScene, assets);

        var copied = SceneCapture.Capture([robot, props, crate]);
        var models = await builder.LoadModelsAsync(copied);
        var added = builder.Add(copied, models, new Vector3<double>(0, 0, 10));
        universe.EntityWorld.ForceUpdate();
        var again = builder.Add(copied, models, new Vector3<double>(0, 0, 20));
        universe.EntityWorld.ForceUpdate();

        var newRobot = added.Single(entity => entity.Name == "Robot A");
        var newCrate = added.Single(entity => entity.Name == "Crate");
        var newProps = added.Single(entity => entity.Name == "Props");
        Assert.Multiple(() =>
        {
            Assert.That(added.Select(entity => entity.Name), Is.EquivalentTo(new[] { "Robot A", "Lamp", "Props", "Crate" }));
            Assert.That(added.Concat(again).Concat(entities).Select(entity => entity.Uid), Is.Unique);
            Assert.That(newRobot.Transform.Position.ToVector(), Is.EqualTo(new Vector3<double>(4, 0, 8)));
            Assert.That(again.Single(entity => entity.Name == "Robot A").Transform.Position.Z, Is.EqualTo(18));
            Assert.That(newRobot.GetComponent<Patrol>().Speed, Is.EqualTo(2.5f));
            Assert.That(newRobot.GetComponent<Patrol>(), Is.Not.SameAs(robot.GetComponent<Patrol>()));
            Assert.That(newCrate.Owner, Is.SameAs(newProps));
            Assert.That(newCrate.Transform.Position, Is.EqualTo(crate.Transform.Position), "where it stood in what came with it");
            Assert.That(newProps.GetComponent<Joint>()?.ConnectedBody, Is.SameAs(newCrate), "the one copied with it");
            Assert.That(universe.EntityWorld.MainScene.Environment.Exposure, Is.EqualTo(-1), "the scene's own");
        });
    }

    [Test]
    public async Task WhatHoldsToAnEntityNotCopied_HoldsToItStill()
    {
        var scene = Sample();
        scene.SpawnPoints[0].Joints = [new SceneJoint { Kind = Adamantium.DarkMatter.JointKind.Fixed, Connected = 50 }];
        var entities = await Build(scene);
        var builder = new SceneBuilder(universe.EntityWorld.MainScene, assets);

        var copied = SceneCapture.Capture([entities.Single(entity => entity.Name == "Start")]);
        var added = builder.Add(copied, await builder.LoadModelsAsync(copied), new Vector3<double>(0, 0, 10));

        Assert.That(added.Single().GetComponent<Joint>()?.ConnectedBody,
            Is.SameAs(entities.Single(entity => entity.Name == "Crate")));
    }

    // One copied out of what it stands in stands where it stood, as big as it was.
    [Test]
    public async Task APartCopiedWithoutWhatItStandsIn_StandsWhereItStood()
    {
        var entities = await Build(Sample());
        var props = entities.Single(entity => entity.Name == "Props");
        props.Transform.SetScaleFactor(3);

        var copied = SceneCapture.Capture([entities.Single(entity => entity.Name == "Crate")]);

        Assert.Multiple(() =>
        {
            Assert.That(copied.Markers, Is.Empty);
            Assert.That(copied.Shapes.Single().Parent, Is.Null);
            Assert.That(copied.Shapes.Single().Position, Is.EqualTo(new WorldPosition(103, 0, 0)));
            Assert.That(copied.Shapes.Single().Scale, Is.EqualTo(new Vector3F(6, 6, 6)));
        });
    }

    // A transient entity - made again whenever it is needed - is left out of the scene saved, with what stands under it,
    // and the scene says it keeps neither; the entity it stands under is saved.
    [Test]
    public void ATransientEntity_IsNotWritten_NorWhatStandsUnderIt()
    {
        var ground = new Entity(null, "Ground");
        ground.AddComponent(new Marker());
        var piece = new Entity(ground, "Piece") { IsTransient = true };
        piece.AddComponent(new Marker());
        var under = new Entity(piece, "Under the piece");
        under.AddComponent(new Marker());
        universe.EntityWorld.EntityManager.AddEntity(ground, universe.EntityWorld.MainScene);
        universe.EntityWorld.ForceUpdate();

        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.Multiple(() =>
        {
            Assert.That(back.Markers.Select(marker => marker.Name), Is.EqualTo(new[] { "Ground" }));
            Assert.That(SceneCapture.IsSaved(ground), Is.True);
            Assert.That(SceneCapture.IsSaved(piece), Is.False);
            Assert.That(SceneCapture.IsSaved(under), Is.False, "under a transient entity");
            Assert.That(piece.Duplicate().IsTransient, Is.True, "a copy is made again as it was");
        });
    }

    [Test]
    public async Task ParentsThatGoRoundInACircle_PutNoEntityInItself()
    {
        var scene = new SceneFile();
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 1, Name = "One", Parent = 2 });
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 2, Name = "Two", Parent = 1 });

        var entities = await Build(scene);

        Assert.That(entities.Count(entity => entity.Owner == null), Is.EqualTo(1));
    }

    [Test]
    public async Task AnIdTakenBefore_LeavesTheLaterEntryOut_AndTheSceneIsBuilt()
    {
        var scene = new SceneFile();
        scene.Models.Add(new SceneModel { Uid = 1, Name = "Robot", Asset = RobotAsset });
        scene.Cameras.Add(new SceneCamera { Uid = 1, Name = "Same id" });
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 2, Name = "Start" });
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 2, Name = "Start again" });

        var entities = await Build(scene);

        Assert.That(entities.Select(entity => entity.Name), Is.EqualTo(new[] { "Robot", "Start" }));
    }

    [Test]
    public async Task AnIdTheWorldHasAlready_LeavesTheEntryOut()
    {
        await Build(Sample());

        var again = await Build(Sample());

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.Empty);
            Assert.That(SceneCapture.Capture(universe.EntityWorld.MainScene).Models, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task TwoComponentsWhoseCodeIsNotLoaded_OnOneEntity_BothStay()
    {
        var scene = new SceneFile();
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 1, Name = "Start" });
        scene.Components.Add(new SceneComponent { On = 1, Type = "ModA.Glow" });
        scene.Components.Add(new SceneComponent { On = 1, Type = "ModB.Hum" });

        await Build(scene);
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.That(back.Components.Select(entry => entry.Type), Is.EqualTo(new[] { "ModA.Glow", "ModB.Hum" }));
    }

    [Test]
    public async Task AnInspectorComponentOfTheEngine_IsSavedByItsTypeAndFields_LikeTheGames()
    {
        var scene = new SceneFile();
        scene.Markers.Add(new SceneMarker { Uid = 1, Name = "Mast" });
        var entry = new SceneComponent { On = 1, Type = typeof(Beacon).FullName };
        entry.Values.Add(new SceneValue(nameof(Beacon.Range), "3.5"));
        entry.Values.Add(new SceneValue(nameof(Beacon.Signal), "SOS"));
        scene.Components.Add(entry);

        var entities = await Build(scene);
        var beacon = entities.Single().GetComponent<Beacon>();
        beacon.Range = 4;
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene).Components.Single();

        Assert.Multiple(() =>
        {
            Assert.That(beacon.Signal, Is.EqualTo("SOS"));
            Assert.That(back.Type, Is.EqualTo(typeof(Beacon).FullName));
            Assert.That(back.Values, Is.EquivalentTo(new[]
            {
                new SceneValue(nameof(Beacon.Range), "4"), new SceneValue(nameof(Beacon.Signal), "SOS")
            }));
        });
    }

    [Test]
    public async Task AnInspectorComponentTurnedOff_StaysOff()
    {
        var scene = new SceneFile();
        scene.Markers.Add(new SceneMarker { Uid = 1, Name = "Post" });
        var entry = new SceneComponent { On = 1, Type = typeof(Lantern).FullName };
        entry.Values.Add(new SceneValue(nameof(Lantern.IsEnabled), "False"));
        scene.Components.Add(entry);

        var entities = await Build(scene);
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene).Components.Single();

        Assert.Multiple(() =>
        {
            Assert.That(entities.Single().GetComponent<Lantern>().IsEnabled, Is.False);
            Assert.That(back.Values, Does.Contain(new SceneValue(nameof(Lantern.IsEnabled), "False")));
        });
    }

    [Test]
    public async Task AComponentWithASectionOfItsOwn_NamedAmongTheComponents_StaysAsItWasRead()
    {
        var scene = new SceneFile();
        scene.Markers.Add(new SceneMarker { Uid = 1, Name = "Mast" });
        scene.Components.Add(new SceneComponent { On = 1, Type = typeof(RigidBody).FullName });
        scene.Components.Add(new SceneComponent { On = 1, Type = typeof(Transform).FullName });

        var entities = await Build(scene);
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.Multiple(() =>
        {
            Assert.That(entities.Single().ContainsComponent<RigidBody>(), Is.False);
            Assert.That(back.Components.Select(each => each.Type),
                Is.EqualTo(new[] { typeof(RigidBody).FullName, typeof(Transform).FullName }));
            Assert.That(back.Markers.Single().Body, Is.Null);
        });
    }

    [Test]
    public async Task AFieldOverridden_IsWrittenOnce_AndOneNamedAsTheEntrysOwnAttributeIsNotWritten()
    {
        var scene = new SceneFile();
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 1, Name = "Start" });
        var entry = new SceneComponent { On = 1, Type = typeof(FastWalker).FullName };
        entry.Values.Add(new SceneValue(nameof(FastWalker.Speed), "7"));
        scene.Components.Add(entry);
        await Build(scene);

        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);
        using var stream = new MemoryStream();
        back.Write(stream);

        Assert.That(back.Components.Single().Values.Select(value => value.Name),
            Is.EquivalentTo(new[] { nameof(FastWalker.Speed) }));
    }

    [Test]
    public async Task WhatStandsInAPartOfAModel_IsWrittenWhereItStands()
    {
        var scene = new SceneFile();
        scene.Models.Add(new SceneModel { Uid = 1, Name = "Robot", Asset = RobotAsset });
        var entities = await Build(scene);
        var body = entities[0].Dependencies.Single(part => part.Name == "Body");
        body.Transform.Position = new WorldPosition(0, 2, 0);
        var lamp = new Entity(null, "Lamp");
        new Adamantium.Engine.Templates.Lights.LightTemplate().Build(lamp, LightType.Point);
        lamp.Transform.Position = new WorldPosition(0, 1, 0);
        universe.EntityWorld.EntityManager.SetOwner(lamp, body);
        universe.EntityWorld.ForceUpdate();

        var written = SceneCapture.Capture(universe.EntityWorld.MainScene).Lights.Single();

        Assert.Multiple(() =>
        {
            Assert.That(written.Parent, Is.EqualTo((UInt128?)1));
            Assert.That(written.Position.Y, Is.EqualTo(3).Within(1e-9));
        });
    }

    [Test]
    public async Task ACameraStoppedFromReturningOnItsOwn_StaysSo_BothWays()
    {
        var scene = new SceneFile();
        scene.Markers.Add(new SceneMarker { Uid = 1, Name = "Car" });
        scene.Cameras.Add(new SceneCamera
        {
            Uid = 2, Name = "Chase", Parent = 1, Type = CameraType.ThirdPersonLocked, ReturnsOnItsOwn = false,
            IsGameCamera = true
        });

        var entities = await Build(scene);
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.Multiple(() =>
        {
            Assert.That(entities.Single(entity => entity.Name == "Chase").GetComponent<Camera>().ReturnsOnItsOwn, Is.False);
            Assert.That(back.Cameras.Single().ReturnsOnItsOwn, Is.False);
            Assert.That(back.Cameras.Single().IsGameCamera, Is.True);
        });
    }

    // A camera following what it stands in, as far from it as it stood when written: not in its middle once read back.
    [Test]
    public async Task AThirdPersonCamerasDistance_IsPreserved_BothWays()
    {
        var scene = new SceneFile();
        scene.Markers.Add(new SceneMarker { Uid = 1, Name = "Car" });
        scene.Cameras.Add(new SceneCamera
        {
            Uid = 2, Name = "Chase", Parent = 1, Position = new WorldPosition(0, -2, 6),
            Type = CameraType.ThirdPersonLocked, Distance = 6.5
        });
        scene.Cameras.Add(new SceneCamera { Uid = 3, Name = "Free", Distance = 4 });

        var entities = await Build(scene);
        var chase = entities.Single(entity => entity.Name == "Chase").GetComponent<Camera>();
        var free = entities.Single(entity => entity.Name == "Free").GetComponent<Camera>();
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.Multiple(() =>
        {
            Assert.That(chase.Radius, Is.EqualTo(6.5), "read");
            Assert.That(chase.LookPoint, Is.Null, "it looks at what it follows");
            Assert.That(free.Radius, Is.Zero, "a free camera orbits nothing");
            Assert.That(back.Cameras.Single(camera => camera.Name == "Chase").Distance, Is.EqualTo(6.5), "written");
            Assert.That(back.Cameras.Single(camera => camera.Name == "Free").Distance, Is.Zero);
        });
    }

    [Test]
    public async Task ACamerasRotation_IsTheWayItFaces_AsAnyOtherEntrys()
    {
        var facing = new QuaternionF(0, 0.47942555f, 0, 0.87758255f);
        var scene = new SceneFile();
        scene.Cameras.Add(new SceneCamera { Uid = 1, Name = "Intro", Rotation = facing.As<double>() });

        var entities = await Build(scene);

        Assert.That(entities[0].GetComponent<Camera>().Rotation, Is.EqualTo(QuaternionF.Conjugate(facing)));
    }

    [Test]
    public async Task ASpotsAngles_ComeBackAsTheyWere()
    {
        var scene = new SceneFile();
        for (var angle = 1; angle < 90; angle++)
        {
            scene.Lights.Add(new SceneLight { Uid = (UInt128)angle, Name = $"{angle}", Type = LightType.Spot, OuterSpotAngle = angle });
        }

        await Build(scene);
        var back = SceneCapture.Capture(universe.EntityWorld.MainScene);

        Assert.That(back.Lights.Select(light => light.OuterSpotAngle), Is.EqualTo(Enumerable.Range(1, 89).Select(a => (float)a)));
    }

    [Test]
    public async Task ARotationThatIsNone_IsTakenAsNone()
    {
        var scene = new SceneFile();
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 1, Name = "Start", Rotation = new Quaternion<double>(0, 0, 0, 0) });
        scene.SpawnPoints.Add(new SceneSpawnPoint { Uid = 2, Name = "Turned", Rotation = new Quaternion<double>(0, 1, 0, 1) });

        var entities = await Build(scene);

        Assert.Multiple(() =>
        {
            Assert.That(entities[0].Transform.Rotation, Is.EqualTo(Quaternion<double>.Identity));
            Assert.That(entities[1].Transform.Rotation.IsNormalized, Is.True);
        });
    }

    [Test]
    public async Task AnEntryWithNoName_GetsAnEmptyOne()
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            "<Scene Version=\"1\"><SpawnPoints><SpawnPoint Uid=\"1\" Position=\"0 0 0\" /></SpawnPoints></Scene>"));

        var entities = await Build(SceneFile.Read(stream));

        Assert.That(entities[0].Name, Is.EqualTo(""));
    }

}
