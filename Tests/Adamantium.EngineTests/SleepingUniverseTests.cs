using System;
using System.Threading;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A universe that draws on demand, asleep: a gamepad, which sends no messages, wakes it - and only when there
/// is something to read.</summary>
[TestFixture]
public class SleepingUniverseTests
{
    private static readonly TimeSpan LongWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(400);

    private FakeGamepadBackend backend;
    private FakeGamepad gamepad;
    private TestOutput output;
    private Universe universe;
    private int frames;

    [SetUp]
    public void Build()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        backend = new FakeGamepadBackend();
        gamepad = new FakeGamepad();
        backend.Connected.Add(gamepad);
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        registry.RegisterInstance<IGamepadBackend>(backend);
        registry.RegisterInstance<IGraphicsDeviceFactory>(new DevicelessFactory());
        universe = new Universe(UniverseMode.Slave, false, container, new NoDeviceGraphicsService());
        output = new TestOutput(backend) { Width = 0, Height = 0 };
        universe.AddOutput(output);
        universe.FrameMode = FrameMode.OnDemand;
        frames = 0;
        universe.FrameFinished += OnFrameFinished;
        universe.StartHostedLoop();
        Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref frames) > 0, LongWait), Is.True, "the first frame");
        FallAsleep();
    }

    [TearDown]
    public void Stop()
    {
        universe.ShutDown();
        universe.FrameFinished -= OnFrameFinished;
    }

    [Test]
    public void AStickPushed_WakesIt()
    {
        var before = FramesSoFar;

        gamepad.State.LeftThumb = new Vector2F(1, 0);

        Assert.That(SpinWait.SpinUntil(() => FramesSoFar > before, LongWait), Is.True);
    }

    // A game may gather what is held without the world changing; let go of, it leaves the universe asleep again.
    [Test]
    public void AButtonHeld_KeepsFramesComing_UntilItIsLetGoOf()
    {
        var before = FramesSoFar;

        gamepad.State.Buttons = GamepadButton.A;
        var framesCame = SpinWait.SpinUntil(() => FramesSoFar > before + 10, LongWait);
        gamepad.State.Buttons = GamepadButton.None;

        Assert.That(framesCame, Is.True);
        FallAsleep();
    }

    [Test]
    public void AStickPushed_WhileTheSimulationIsPaused_LeavesItAsleep()
    {
        universe.IsSimulationPaused = true;
        FallAsleep();
        Thread.Sleep(Quiet);
        var before = FramesSoFar;

        gamepad.State.LeftThumb = new Vector2F(1, 0);
        Thread.Sleep(Quiet);

        Assert.That(FramesSoFar, Is.EqualTo(before));
    }

    // Nothing but the stick asks for frames.
    [Test]
    public void AStickHeld_FliesTheCamera_AsLongAsItIsHeld()
    {
        var position = WorldPosition.Zero;
        var camera = new CameraTemplate().BuildEntity(null, "Camera", position, Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        universe.Post(() =>
        {
            universe.Satellites.Add(new Observatory(universe, universe.EntityWorld));
            universe.EntityWorld.CreateService<InputService>(universe.EntityWorld);
            universe.EntityWorld.EntityManager.AddEntity(camera);
            output.Camera = camera.GetComponent<Camera>();
        });
        FallAsleep();
        var start = camera.Transform.Position;

        gamepad.State.LeftThumb = new Vector2F(0, 1);
        var flown = SpinWait.SpinUntil(() => (camera.Transform.Position - start).Length() > 0, LongWait);
        var early = camera.Transform.Position;
        Thread.Sleep(Quiet);
        var later = camera.Transform.Position;
        gamepad.State.LeftThumb = default;
        FallAsleep();

        Assert.Multiple(() =>
        {
            Assert.That(flown, Is.True, "sets off");
            Assert.That((later - early).Length(), Is.GreaterThan(0), "flies on");
        });
    }

    [Test]
    public void AGamepadAtRest_LeavesItAsleep()
    {
        var before = FramesSoFar;

        Thread.Sleep(Quiet);

        Assert.That(FramesSoFar, Is.EqualTo(before));
    }

    // A game with no focus is not played: its gamepad belongs to whoever has it.
    [Test]
    public void AStickPushed_WhereNoOutputReadsIt_LeavesItAsleep()
    {
        output.KeyboardFocused = false;
        Thread.Sleep(Quiet);
        var before = FramesSoFar;

        gamepad.State.LeftThumb = new Vector2F(1, 0);
        Thread.Sleep(Quiet);

        Assert.That(FramesSoFar, Is.EqualTo(before));
    }

    [Test]
    public void AGamepadConnected_WakesIt_AndStopsBuzzingOnTime()
    {
        var arrived = new FakeGamepad();
        var before = FramesSoFar;

        backend.Connected = [gamepad, arrived];

        Assert.Multiple(() =>
        {
            Assert.That(SpinWait.SpinUntil(() => FramesSoFar > before, LongWait), Is.True);
            Assert.That(SpinWait.SpinUntil(() => arrived.VibrationsSet == 2, LongWait), Is.True, "told to stop");
            Assert.That(arrived.LowFrequency, Is.Zero);
        });
    }

    private int FramesSoFar => Volatile.Read(ref frames);

    private void OnFrameFinished(object sender, EventArgs e) => Interlocked.Increment(ref frames);

    // Once the first gamepad's greeting is over too, no frame comes.
    private void FallAsleep()
    {
        var seen = -1;
        Assert.That(SpinWait.SpinUntil(() =>
        {
            if (gamepad.VibrationsSet < 2)
            {
                return false;
            }

            var last = seen;
            seen = FramesSoFar;
            Thread.Sleep(100);
            return last == seen && FramesSoFar == seen;
        }, LongWait), Is.True, "falls asleep");
    }
}
