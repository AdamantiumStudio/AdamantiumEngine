using System.Linq;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The camera of a scene marked as the one a game is seen through.</summary>
[TestFixture]
public class GameCameraTests
{
    private TestUniverse universe;
    private Scene scene;

    [SetUp]
    public void BuildScene()
    {
        universe = new TestUniverse();
        scene = universe.EntityWorld.MainScene;
    }

    [Test]
    public void TheOneMarked_IsTheOneAGameStartsWith_AndWithNoneMarkedTheFirst()
    {
        var first = Add("First");
        var second = Add("Second");
        Assert.That(scene.FindGameCamera(IsOwn), Is.SameAs(first));

        second.IsGameCamera = true;
        Assert.That(scene.FindGameCamera(IsOwn), Is.SameAs(second));

        second.IsGameCamera = false;
        Assert.That(scene.FindGameCamera(IsOwn), Is.SameAs(first));
    }

    [Test]
    public void OneMarked_TakesTheMarkFromTheOther()
    {
        var first = Add("First");
        var second = Add("Second");
        first.IsGameCamera = true;

        scene.GameCamera = second;
        Assert.That((first.IsGameCamera, second.IsGameCamera), Is.EqualTo((false, true)));

        scene.GameCamera = null;
        Assert.That((second.IsGameCamera, scene.GameCamera), Is.EqualTo((false, (Camera)null)));
    }

    [Test]
    public void AMarkedOneComingIn_LeavesTheMarkWhereItIs()
    {
        var first = Add("First", isMarked: true);
        var second = Add("Second", isMarked: true);

        Assert.That((scene.GameCamera, second.IsGameCamera), Is.EqualTo((first, false)));
    }

    [Test]
    public void SetOrComingInMarked_IsToldOf()
    {
        var told = 0;
        scene.GameCameraChanged += (_, _) => told++;
        var first = Add("First");
        Assert.That(told, Is.Zero);

        scene.GameCamera = first;
        Assert.That(told, Is.EqualTo(1));

        scene.GameCamera = null;
        Add("Second", isMarked: true);
        Assert.That(told, Is.EqualTo(2));
    }

    [Test]
    public void SwitchedInAGame_GoesBackAsTheSceneIsPutBack()
    {
        var first = Add("First", isMarked: true);
        var second = Add("Second");
        var snapshot = SceneSnapshot.Take(scene);

        scene.GameCamera = second;
        snapshot.Restore();
        universe.EntityWorld.ForceUpdate();

        Assert.That((scene.GameCamera, second.IsGameCamera), Is.EqualTo((first, false)));
    }

    [Test]
    public void TheMark_IsWrittenAndReadBack()
    {
        Add("First");
        Add("Second", isMarked: true);
        var file = SceneCapture.Capture(scene);

        Assert.That(file.Cameras.Where(camera => camera.IsGameCamera).Select(camera => camera.Name),
            Is.EqualTo(new[] { "Second" }));
    }

    private static bool IsOwn(Camera camera) => false;

    private Camera Add(string name, bool isMarked = false)
    {
        var entity = new Entity(null, name);
        var camera = new Camera { IsGameCamera = isMarked };
        entity.AddComponent(camera);
        universe.EntityWorld.EntityManager.AddEntity(entity, scene);
        universe.EntityWorld.ForceUpdate();
        return camera;
    }
}
