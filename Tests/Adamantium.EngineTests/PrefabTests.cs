using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>What is put together once and saved as a prefab is put in any scene as it is; a scene writes only what a copy
/// has otherwise, and a change of the prefab reaches its copies but not what they have of their own.</summary>
[TestFixture]
public class PrefabTests
{
    private const string BodyAsset = "Models/truck.glb";
    private const string TruckAsset = "Machines/Truck.aprefab";
    private const string ConvoyAsset = "Machines/Convoy.aprefab";

    private string folder;
    private TestUniverse universe;
    private CountingAssets assets;

    [SetUp]
    public void SetUp()
    {
        folder = Directory.CreateTempSubdirectory("prefabs").FullName;
        universe = NewUniverse();
        assets = new CountingAssets();
        assets.Assets[BodyAsset] = Body();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(folder, true);

    private static TestUniverse NewUniverse()
    {
        var made = new TestUniverse();
        made.Satellites.Add<IUniverse>(made);
        return made;
    }

    private static SceneData Body()
    {
        var scene = new SceneData { Name = "truck.glb", Source = BodyAsset };
        scene.Models = scene.CreateMesh(null, "", "Truck");
        foreach (var name in new[] { "Wheel", "Wheel", "Cabin" })
        {
            scene.CreateMesh(scene.Models, name + scene.Models.Dependencies.Count, name).Meshes.Add(
                new Mesh(PrimitiveType.TriangleList).SetPoints([new Vector3<double>(-1, -1, -1), new Vector3<double>(1, 1, 1)]));
        }

        return scene;
    }

    // A box with the truck's model and a camera in it; its component names the second wheel and the camera by id.
    private static SceneFile Truck()
    {
        var scene = new SceneFile();
        var box = new SceneShape { Uid = 1, Name = "Truck", Type = typeof(CubeShape).FullName,
            Position = new WorldPosition(5, 1, 7) };
        box.Values.Add(new SceneValue(nameof(CubeShape.Size), "3, 2, 8"));
        scene.Shapes.Add(box);
        scene.Models.Add(new SceneModel { Uid = 2, Name = "Truck model", Parent = 1, Asset = BodyAsset });
        scene.Cameras.Add(new SceneCamera
        {
            Uid = 3, Name = "Chase", Parent = 1, Position = new WorldPosition(0, 3, -9),
                FieldOfView = 60, Near = 0.1f, Far = 500
        });
        scene.Markers.Add(new SceneMarker { Uid = 4, Name = "Hook", Parent = 1,
            Position = new WorldPosition(0, 0, -4) });
        var patrol = new SceneComponent { On = 1, Type = typeof(Patrol).FullName };
        patrol.Values.Add(new SceneValue(nameof(Patrol.Speed), "15"));
        patrol.Values.Add(new SceneValue(nameof(Patrol.Route),
            $"{SceneText.Format(ModelPartPath.UidOf(2, "Wheel[1]"))}, {SceneText.Format((UInt128)3)}"));
        scene.Components.Add(patrol);
        return scene;
    }

    private Scene Scene => universe.EntityWorld.MainScene;

    private IWorldCode Code => universe.Satellites.Get<IWorldCode>();

    private async Task<IReadOnlyList<Entity>> Build(SceneFile scene)
    {
        var entities = await new SceneBuilder(Scene, assets).Build(scene);
        universe.EntityWorld.ForceUpdate();
        return entities;
    }

    private void Write(string asset, SceneFile file)
    {
        var path = Path.Combine(folder, Path.GetFileName(asset));
        file.Fold(Code).Write(path);
        assets.Files[asset] = path;
    }

    // The truck set up in a scene of its own and saved.
    private async Task MakeTruck()
    {
        var made = await Build(Truck());
        Write(TruckAsset, Prefab.Capture(made.Single(entity => entity.Name == "Truck")));
        universe = NewUniverse();
    }

    private static SceneFile With(params (string Asset, UInt128 Uid)[] copies)
    {
        var scene = new SceneFile { Uid = 1000 };
        foreach (var (asset, uid) in copies)
        {
            scene.Prefabs.Add(new ScenePrefab
            {
                Uid = uid, Name = $"Copy {uid}", Asset = asset, Position = new WorldPosition((double)uid, 0, 0)
            });
        }

        return scene;
    }

    private Entity Copy(UInt128 uid) => Scene.RootEntities.Single(entity => entity.Uid == uid);

    private static Entity In(Entity owner, string name) => All(owner).Single(entity => entity.Name == name);

    private static IEnumerable<Entity> All(Entity owner) => owner.Dependencies.SelectMany(All).Prepend(owner);

    private SceneFile Saved()
    {
        using var stream = new MemoryStream();
        SceneCapture.Capture(Scene).Fold(Code).Write(stream);
        stream.Position = 0;
        return SceneFile.Read(stream);
    }

    private async Task Reload()
    {
        var saved = Saved();
        universe = NewUniverse();
        await Build(saved);
    }

    private async Task Remake(string asset, Action<ScenePrefab> edit = null)
    {
        var builder = new SceneBuilder(Scene, assets);
        var prefab = await Prefab.LoadAsync(asset, assets);
        var models = await builder.LoadModelsAsync(prefab);
        builder.Remake(Scene.RootEntities.Where(entity => entity.GetComponent<PrefabCopy>()?.Prefab.Asset == asset).ToList(), prefab, models,
            edit);
        universe.EntityWorld.ForceUpdate();
    }

    private static void AssertNamesItsOwnParts(Entity truck)
    {
        var wheels = In(truck, "Truck model").Dependencies.Where(entity => entity.Name == "Wheel").ToList();
        Assert.That(truck.GetComponent<Patrol>().Route,
            Is.EqualTo($"{SceneText.Format(wheels[1].Uid)}, {SceneText.Format(In(truck, "Chase").Uid)}"));
    }

    [Test]
    public async Task EachCopy_IsWholeWhereItIsPut_AndNamesItsOwnParts()
    {
        await MakeTruck();

        await Build(With((TruckAsset, 77), (TruckAsset, 88)));

        foreach (var truck in new[] { Copy(77), Copy(88) })
        {
            AssertNamesItsOwnParts(truck);
            Assert.That(truck.Name, Is.EqualTo($"Copy {truck.Uid}"));
            Assert.That(truck.Transform.Position.X, Is.EqualTo((double)truck.Uid));
            Assert.That(truck.GetComponent<Patrol>().Speed, Is.EqualTo(15));
            Assert.That(truck.GetComponent<CubeShape>().Size, Is.EqualTo(new Vector3<double>(3, 2, 8)));
            Assert.That(In(truck, "Hook").Transform.Position.Z, Is.EqualTo(-4));
        }

        Assert.That(All(Copy(77)).Concat(All(Copy(88))).Select(entity => entity.Uid), Is.Unique);
        Assert.That(assets.Loads[BodyAsset], Is.EqualTo(2), "once when it was set up, once for both");
    }

    [Test]
    public async Task ACopyLeftAsItIs_IsWrittenAsItsPrefabAndPlaceAlone()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77)));
        Copy(77).Transform.Position = new WorldPosition(1, 2, 3);
        Copy(77).Name = "Mine";

        var saved = Saved();

        var copy = saved.Prefabs.Single();
        Assert.Multiple(() =>
        {
            Assert.That(copy.HasChanges, Is.False, string.Join("; ", copy.Changes.Select(each => $"{each.On} {each.Type} {each.At} {each.Name}={each.Value}")));
            Assert.That(copy.Name, Is.EqualTo("Mine"));
            Assert.That(copy.Position, Is.EqualTo(new WorldPosition(1, 2, 3)));
            Assert.That(saved.Entries(), Is.Empty);
            Assert.That(saved.Components, Is.Empty);
        });
    }

    // A name is a text: told apart by the case of its letters and by its zeros.
    [TestCase("Hook", "hook")]
    [TestCase("1", "01")]
    public async Task ANameChangedInItsWritingAlone_IsTheCopysOwn(string was, string now)
    {
        var truck = Truck();
        truck.Markers[0].Name = was;
        Write(TruckAsset, Prefab.Capture((await Build(truck)).Single(entity => entity.Name == "Truck")));
        universe = NewUniverse();
        await Build(With((TruckAsset, 10)));
        In(Copy(10), was).Name = now;

        var changes = SceneCapture.Capture(Scene).Fold(Code).Prefabs.Single().Changes;

        Assert.That(changes.Select(change => (change.Name, change.Value)), Is.EqualTo(new[] { ("Name", now) }));
    }

    [Test]
    public async Task WhatACopyHasOtherwise_IsWrittenAlone_AndReadBack()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77), (TruckAsset, 88)));
        var truck = Copy(77);
        truck.GetComponent<Patrol>().Speed = 5;
        In(truck, "Chase").GetComponent<Camera>().Fov = 80;
        universe.EntityWorld.EntityManager.RemoveEntity(In(truck, "Hook"));
        var lamp = new Entity(null, "Lamp");
        lamp.AddComponent(new Marker());
        lamp.Transform.Position = new WorldPosition(0, 4, 0);
        universe.EntityWorld.EntityManager.SetOwner(lamp, In(truck, "Chase"));
        universe.EntityWorld.ForceUpdate();

        var saved = Saved();
        await Reload();

        truck = Copy(77);
        Assert.Multiple(() =>
        {
            Assert.That(saved.Prefabs[0].Changes.Select(each => (each.Name, each.Value)),
                Is.EquivalentTo(new[] { ("Speed", "5"), ("FieldOfView", "80") }));
            Assert.That(saved.Prefabs[0].Removed, Has.Count.EqualTo(1));
            Assert.That(saved.Prefabs[1].HasChanges, Is.False);
            Assert.That(saved.Entries().Single().Name, Is.EqualTo("Lamp"));
            Assert.That(truck.GetComponent<Patrol>().Speed, Is.EqualTo(5));
            Assert.That(In(truck, "Chase").GetComponent<Camera>().Fov, Is.EqualTo(80));
            Assert.That(All(truck).Select(entity => entity.Name), Has.None.EqualTo("Hook"));
            Assert.That(In(truck, "Lamp").Owner, Is.SameAs(In(truck, "Chase")));
            Assert.That(Copy(88).GetComponent<Patrol>().Speed, Is.EqualTo(15));
        });
        AssertNamesItsOwnParts(truck);
    }

    [Test]
    public async Task WhatIsCopiedAndAdded_IsACopyOfThePrefabToo()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77)));
        Copy(77).GetComponent<Patrol>().Speed = 5;
        var builder = new SceneBuilder(Scene, assets);

        var copied = SceneCapture.Capture([Copy(77)]);
        var added = builder.Add(copied, await builder.LoadModelsAsync(copied), new Vector3<double>(0, 0, 10));
        universe.EntityWorld.ForceUpdate();

        var truck = added.Single(entity => entity.Owner == null);
        AssertNamesItsOwnParts(truck);
        var saved = Saved();
        Assert.Multiple(() =>
        {
            Assert.That(truck.Uid, Is.Not.EqualTo((UInt128)77));
            Assert.That(saved.Prefabs, Has.Count.EqualTo(2));
            Assert.That(saved.Entries(), Is.Empty);
            Assert.That(saved.Prefabs.Select(copy => copy.Changes.Single().Value), Is.All.EqualTo("5"));
        });
    }

    // Of no prefab, what is pasted names its own parts all the same.
    [Test]
    public async Task WhatIsPasted_NamesItsOwnParts()
    {
        var made = await Build(Truck());
        var builder = new SceneBuilder(Scene, assets);

        var copied = SceneCapture.Capture([made.Single(entity => entity.Name == "Truck")]);
        var added = builder.Add(copied, await builder.LoadModelsAsync(copied), new Vector3<double>(0, 0, 10));

        AssertNamesItsOwnParts(added.Single(entity => entity.Name == "Truck"));
    }

    [Test]
    public async Task AChangeOfThePrefab_ReachesItsCopies_ButNotWhatTheyHaveOfTheirOwn()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77), (TruckAsset, 88), (TruckAsset, 99)));
        Copy(88).GetComponent<Patrol>().Speed = 5;
        var chase = In(Copy(99), "Chase");
        // Changed on one copy, then written to the prefab.
        var truck = Copy(77);
        truck.GetComponent<Patrol>().Speed = 25;
        truck.GetComponent<Patrol>().Goal = new Vector3F(1, 2, 3);
        universe.EntityWorld.EntityManager.RemoveEntity(In(truck, "Hook"));
        var lamp = new Entity(null, "Lamp");
        lamp.AddComponent(new Marker());
        universe.EntityWorld.EntityManager.SetOwner(lamp, truck);
        universe.EntityWorld.ForceUpdate();
        Write(TruckAsset, Prefab.Capture(truck, truck.GetComponent<PrefabCopy>().Prefab));

        await Remake(TruckAsset);

        Assert.Multiple(() =>
        {
            Assert.That(Copy(99).GetComponent<Patrol>().Speed, Is.EqualTo(25));
            Assert.That(Copy(88).GetComponent<Patrol>().Speed, Is.EqualTo(5), "its own");
            Assert.That(Copy(88).GetComponent<Patrol>().Goal, Is.EqualTo(new Vector3F(1, 2, 3)));
            Assert.That(In(Copy(99), "Chase"), Is.SameAs(chase), "changed in place");
            foreach (var copy in new[] { 77, 88, 99 })
            {
                Assert.That(All(Copy((UInt128)copy)).Select(entity => entity.Name), Has.None.EqualTo("Hook"));
                Assert.That(In(Copy((UInt128)copy), "Lamp").Owner, Is.SameAs(Copy((UInt128)copy)));
            }

            Assert.That(In(Copy(77), "Lamp"), Is.SameAs(lamp));
            Assert.That(Copy(99).Transform.Position.X, Is.EqualTo(99));
        });
        AssertNamesItsOwnParts(Copy(99));
        var saved = Saved();
        Assert.That(saved.Prefabs.Select(copy => copy.Changes.Count), Is.EqualTo(new[] { 0, 1, 0 }));
        Assert.That(saved.Entries(), Is.Empty);
    }

    [Test]
    public async Task ACopysOwnSettings_ArePutBackToThePrefabs()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77)));
        Copy(77).GetComponent<Patrol>().Speed = 5;
        universe.EntityWorld.EntityManager.RemoveEntity(In(Copy(77), "Hook"));
        universe.EntityWorld.ForceUpdate();

        await Remake(TruckAsset, copy =>
        {
            copy.Changes.Clear();
            copy.Removed.Clear();
        });

        Assert.That(Copy(77).GetComponent<Patrol>().Speed, Is.EqualTo(15));
        Assert.That(In(Copy(77), "Hook").Transform.Position.Z, Is.EqualTo(-4));
        Assert.That(Saved().Prefabs.Single().HasChanges, Is.False);
    }

    // A convoy of two trucks: each truck in it is a copy of its own prefab, one with a setting of its own.
    [Test]
    public async Task APrefabOfPrefabs_TakesTheChangesOfThoseInIt()
    {
        await MakeTruck();
        var convoy = With((TruckAsset, 77), (TruckAsset, 88));
        convoy.Markers.Add(new SceneMarker { Uid = 5, Name = "Convoy", Kind = SceneMarkerKind.Group });
        foreach (var copy in convoy.Prefabs)
            copy.Parent = 5;
        await Build(convoy);
        In(Scene.RootEntities.Single(), "Copy 88").GetComponent<Patrol>().Speed = 5;
        Write(ConvoyAsset, Prefab.Capture(Scene.RootEntities.Single()));
        universe = NewUniverse();

        await Build(With((ConvoyAsset, 500)));
        var trucks = Copy(500).Dependencies.ToList();
        foreach (var truck in trucks)
            AssertNamesItsOwnParts(truck);

        Assert.That(trucks.Select(truck => truck.GetComponent<Patrol>().Speed), Is.EqualTo(new[] { 15, 5 }));
        Assert.That(Saved().Prefabs.Single().HasChanges, Is.False);

        trucks[0].GetComponent<Patrol>().Goal = new Vector3F(9, 9, 9);
        await Reload();
        Assert.That(Copy(500).Dependencies[0].GetComponent<Patrol>().Goal, Is.EqualTo(new Vector3F(9, 9, 9)));

        // The truck's prefab changes: the convoy's trucks follow, but for the speed set in the convoy.
        var file = SceneFile.Read(assets.Files[TruckAsset]);
        var values = file.Components.Single().Values;
        values[values.FindIndex(value => value.Name == "Speed")] = new SceneValue("Speed", "40");
        file.Write(assets.Files[TruckAsset]);
        await Remake(ConvoyAsset);
        Assert.That(Copy(500).Dependencies.Select(truck => truck.GetComponent<Patrol>().Speed), Is.EqualTo(new[] { 40, 5 }));
        Assert.That(Copy(500).Dependencies[0].GetComponent<Patrol>().Goal, Is.EqualTo(new Vector3F(9, 9, 9)));
        AssertNamesItsOwnParts(Copy(500).Dependencies[0]);
    }

    [Test]
    public async Task ACopyWhosePrefabIsGone_StaysAsItWasRead()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77)));
        Copy(77).GetComponent<Patrol>().Speed = 5;
        var lamp = new Entity(null, "Lamp");
        lamp.AddComponent(new Marker());
        universe.EntityWorld.EntityManager.SetOwner(lamp, In(Copy(77), "Hook"));
        universe.EntityWorld.ForceUpdate();
        var path = assets.Files[TruckAsset];
        assets.Files.Remove(TruckAsset);
        await Reload();
        Copy(77).Transform.Position = new WorldPosition(0, 0, 50);
        Assert.That(Copy(77).Dependencies, Is.Empty);

        assets.Files[TruckAsset] = path;
        await Reload();

        Assert.That(Copy(77).GetComponent<Patrol>().Speed, Is.EqualTo(5));
        Assert.That(Copy(77).Transform.Position.Z, Is.EqualTo(50));
        Assert.That(In(Copy(77), "Lamp").Owner, Is.SameAs(In(Copy(77), "Hook")));
    }

    [Test]
    public async Task APrefabWithACopyOfItself_IsPutWithoutIt()
    {
        await MakeTruck();
        var file = SceneFile.Read(assets.Files[TruckAsset]);
        file.Prefabs.Add(new ScenePrefab { Uid = 9, Name = "Itself", Asset = TruckAsset, Parent = file.Uid });
        file.Write(assets.Files[TruckAsset]);

        await Build(With((TruckAsset, 77)));

        AssertNamesItsOwnParts(Copy(77));
        Assert.That(In(Copy(77), "Itself").Dependencies, Is.Empty);
        Assert.That(Saved().Prefabs.Single().HasChanges, Is.False);
    }

    // The scene a game holds whole comes back from its text the same.
    [Test]
    public async Task ASceneWrittenWhole_IsReadAsTheSameCopies()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77)));
        Copy(77).GetComponent<Patrol>().Speed = 5;
        using var stream = new MemoryStream();
        SceneCapture.Capture(Scene).Write(stream);
        stream.Position = 0;
        universe = NewUniverse();

        await Build(SceneFile.Read(stream));

        AssertNamesItsOwnParts(Copy(77));
        Assert.That(Saved().Prefabs.Single().Changes.Single().Value, Is.EqualTo("5"));
    }

    [Test]
    public async Task ACopyMadeApart_JoinsTheSceneOnlyOnceItIsAdded()
    {
        await MakeTruck();
        var builder = new SceneBuilder(Scene, assets);
        var prefab = await Prefab.LoadAsync(TruckAsset, assets);
        var models = await builder.LoadModelsAsync(prefab);

        var made = builder.MakeApart(prefab, models);
        universe.EntityWorld.ForceUpdate();
        Assert.That(Scene.RootEntities, Is.Empty);

        universe.EntityWorld.EntityManager.AddEntity(made, Scene);
        universe.EntityWorld.ForceUpdate();
        AssertNamesItsOwnParts(Copy(made.Uid));
        Assert.That(made.Name, Is.EqualTo("Truck"));
        Assert.That(Prefab.FindChanges(made).HasChanges, Is.False);
    }

    [Test]
    public async Task TheOriginalOfACopy_IsWhatThePrefabHas_UnderTheCopysIds()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77)));
        var truck = Copy(77);
        truck.GetComponent<Patrol>().Speed = 5;

        var original = new SceneBuilder(Scene, assets).MakeOriginal(truck);
        universe.EntityWorld.ForceUpdate();

        Assert.That(original.Uid, Is.EqualTo(truck.Uid));
        Assert.That(original.GetComponent<Patrol>().Speed, Is.EqualTo(15));
        Assert.That(original.GetComponent<Patrol>().Route, Is.EqualTo(truck.GetComponent<Patrol>().Route));
        Assert.That(In(original, "Hook").Uid, Is.EqualTo(In(truck, "Hook").Uid));
        Assert.That(Scene.RootEntities.Single(), Is.SameAs(truck));
        Assert.That(Prefab.FindChanges(truck).Changes.Single().Name, Is.EqualTo(nameof(Patrol.Speed)));
    }

    [Test]
    public async Task APrefab_IsEditedInTheSceneOfItsFile_AndOfThoseItIsMadeOf()
    {
        await MakeTruck();
        await Build(With((TruckAsset, 77)));
        var convoy = new Entity(null, "Convoy");
        convoy.AddComponent(new Marker());
        universe.EntityWorld.EntityManager.AddEntity(convoy, Scene);
        universe.EntityWorld.ForceUpdate();
        universe.EntityWorld.EntityManager.SetOwner(Copy(77), convoy);
        universe.EntityWorld.ForceUpdate();
        Write(ConvoyAsset, Prefab.Capture(convoy));

        var ownScene = universe.EntityWorld.CreateScene("Truck", SceneFile.Read(assets.Files[TruckAsset]).Uid.Value);

        Assert.That((await Prefab.LoadAsync(TruckAsset, assets)).IsEditedIn(ownScene), Is.True);
        Assert.That((await Prefab.LoadAsync(ConvoyAsset, assets)).IsEditedIn(ownScene), Is.True);
        Assert.That((await Prefab.LoadAsync(ConvoyAsset, assets)).IsEditedIn(Scene), Is.False);
    }

    [Test]
    public void APicture_IsListedAsPartOfItsPrefab()
    {
        foreach (var name in new[] { "Truck.aprefab", "Truck.aprefab.png", "Truck.png" })
            File.WriteAllBytes(Path.Combine(folder, name), []);

        var listed = universe.CreateAssetService().GetAssets(folder);

        Assert.That(listed.Select(asset => (Path.GetFileName(asset.FilePath), asset.Kind)),
            Is.EquivalentTo(new[] { ("Truck.aprefab", AssetKind.Prefab), ("Truck.png", AssetKind.Image) }));
    }
}
