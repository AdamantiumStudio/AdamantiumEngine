using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>Of a scene's objects asking for the player, the player is in charge of one; in a game its camera goes along
/// as they are put in charge of another.</summary>
[TestFixture]
public class PlayerControlledTests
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
    public void OneTurnedOn_TakesThePlayerFromTheOther()
    {
        var first = Add("First", asks: true);
        var second = Add("Second", asks: false);

        second.IsPlayerControlled = true;

        Assert.Multiple(() =>
        {
            Assert.That(scene.PlayerControlled, Is.SameAs(second));
            Assert.That(first.IsPlayerControlled, Is.False);
        });
    }

    [Test]
    public void OnePlacedLater_LeavesThePlayerWhereTheyAre()
    {
        var first = Add("First", asks: true);
        Assert.That(scene.PlayerControlled, Is.SameAs(first));

        var second = Add("Second", asks: true);

        Assert.Multiple(() =>
        {
            Assert.That(scene.PlayerControlled, Is.SameAs(first));
            Assert.That(second.IsPlayerControlled, Is.False, "one asks at a time");
        });

        scene.PutPlayerInChargeOf(second);
        Assert.That((scene.PlayerControlled, first.IsPlayerControlled), Is.EqualTo((second, false)));

        scene.PutPlayerInChargeOf(null);
        Assert.That((scene.PlayerControlled, second.IsPlayerControlled), Is.EqualTo(((IPlayerControlled)null, false)));
    }

    [Test]
    public void OneOff_OrTakenOut_LeavesThePlayerInChargeOfNothing()
    {
        var first = Add("First", asks: true);

        first.IsEnabled = false;
        Assert.That(scene.PlayerControlled, Is.Null);
        first.IsEnabled = true;
        Assert.That(scene.PlayerControlled, Is.SameAs(first));

        universe.EntityWorld.EntityManager.RemoveEntity(first.Owner);
        universe.EntityWorld.ForceUpdate();
        Assert.That(scene.PlayerControlled, Is.Null);
    }

    [Test]
    public void AGame_StartsWithTheCameraBehindWhatThePlayerIsInChargeOf()
    {
        var first = Add("First", asks: false);
        Hang(first.Owner);
        var second = Add("Second", asks: true);
        var its = Hang(second.Owner);

        Assert.That(scene.FindGameCamera(IsOwn), Is.SameAs(its));

        second.IsPlayerControlled = false;
        Assert.That(scene.FindGameCamera(IsOwn), Is.SameAs(first.Owner.Dependencies[0].GetComponent<Camera>()));
    }

    [Test]
    public void PutInChargeOfAnother_InAGame_TheCameraGoesBehindIt()
    {
        universe.Satellites.Add<IUniverse>(universe);
        var output = new TestOutput { Scene = scene };
        universe.Add(output);
        universe.Satellites.Add(new Observatory(universe, universe.EntityWorld));
        universe.Satellites.Add(new InputActions());
        var input = new InputService(universe.EntityWorld);
        var first = Add("First", asks: true);
        var second = Add("Second", asks: false);
        var camera = Hang(first.Owner);
        output.Camera = camera;
        var run = GameRun.Start(scene);
        Frame(input);

        second.IsPlayerControlled = true;
        Frame(input);

        Assert.That(camera.Subject, Is.SameAs(second.Owner));
        run.Stop();
    }

    private static bool IsOwn(Camera camera) => false;

    private void Frame(InputService input)
    {
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        input.Update(default);
    }

    private Player Add(string name, bool asks)
    {
        var entity = new Entity(null, name);
        var player = new Player { IsPlayerControlled = asks };
        entity.AddComponent(player);
        universe.EntityWorld.EntityManager.AddEntity(entity, scene);
        universe.EntityWorld.ForceUpdate();
        return player;
    }

    private Camera Hang(Entity on)
    {
        var entity = new Entity(on, "Camera");
        var camera = new Camera();
        entity.AddComponent(camera);
        camera.SetThirdPersonCamera(on, Vector3F.Zero, CameraType.ThirdPersonLocked, null, 5);
        universe.EntityWorld.ForceUpdate();
        return camera;
    }

    private sealed class Player : ActivatableComponent, IPlayerControlled
    {
        private bool _asks;

        public bool IsPlayerControlled
        {
            get => _asks;
            set
            {
                _asks = value;
                if (value)
                {
                    Owner?.Scene?.PutPlayerInChargeOf(this);
                }
            }
        }

        public string Hud => null;

        public string StandardHud => null;
    }
}
