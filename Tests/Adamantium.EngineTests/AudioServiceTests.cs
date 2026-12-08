using System;
using System.Linq;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Audio;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Mathematics;
using Adamantium.Pulsar;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The sound of a game: the scene's audio sources play while it plays, heard from the listener, paused with the
/// game, and stopped with it. The engine is rendered by hand; no device is opened.</summary>
[TestFixture]
public class AudioServiceTests
{
    private const double FrameSeconds = 1.0 / 60;
    private const string Hum = "Sounds/Hum";

    private TestUniverse _universe;
    private EntityWorld _world;
    private AudioService _audio;
    private CountingAssets _assets;
    private GameRun _run;

    [SetUp]
    public void MakeWorld()
    {
        _universe = new TestUniverse();
        _world = _universe.EntityWorld;
        _assets = new CountingAssets();
        // A second of a steady hum, of one channel.
        _assets.Assets[Hum] = new SoundData(new AudioFormat(48000, 1), Enumerable.Repeat(0.5f, 48000).ToArray());
        _universe.Satellites.Add<IAssetService>(_assets);
        _audio = new AudioService(_world, opensDevice: false);
        _world.AddService(_audio);
        Settle();
    }

    [TearDown]
    public void StopGame()
    {
        _run?.Stop();
    }

    [Test]
    public void ASourcePlayingOnStart_IsHeard()
    {
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);

        Play();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.IsPlaying(hum), Is.True);
            Assert.That(Loudness(), Is.GreaterThan(0.1f));
        });
    }

    [Test]
    public void ASourceNotPlayingOnStart_IsSilentUntilTheGameAsks()
    {
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        hum.GetComponent<AudioSource>().PlaysOnStart = false;
        Play();
        Frame();
        var before = Loudness();

        _audio.Play(hum);

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Zero);
            Assert.That(_audio.IsPlaying(hum), Is.True);
            Assert.That(Loudness(), Is.GreaterThan(0.1f));
        });
    }

    [Test]
    public void ASourceStopped_IsSilent()
    {
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();

        _audio.Stop(hum);
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.IsPlaying(hum), Is.False);
            Assert.That(Loudness(), Is.Zero);
        });
    }

    // With no listener and no camera, who hears is at the origin, +X on the right.
    [Test]
    public void ASourceOnTheRight_IsHeardOnTheRight()
    {
        AddSource("Hum", new WorldPosition(5, 0, 0));

        Play();
        Frame();
        var (left, right) = Sides();

        Assert.That(right, Is.GreaterThan(left * 2));
    }

    // The source at +5 is on the left of a listener at +10.
    [Test]
    public void TheActiveListener_IsWhoHears()
    {
        AddSource("Hum", new WorldPosition(5, 0, 0));
        AddListener("Ears", new WorldPosition(10, 0, 0));

        Play();
        Frame();
        var (left, right) = Sides();

        Assert.That(left, Is.GreaterThan(right * 2));
    }

    [Test]
    public void AListenerTurnedOn_TurnsTheOthersOff()
    {
        var first = AddListener("First", WorldPosition.Zero).GetComponent<AudioListener>();
        var second = AddListener("Second", WorldPosition.Zero).GetComponent<AudioListener>();
        var secondWasOn = second.IsActive;
        var firstAfterSecond = first.IsActive;

        first.IsActive = true;

        Assert.Multiple(() =>
        {
            Assert.That(secondWasOn, Is.True, "the one added last is on");
            Assert.That(firstAfterSecond, Is.False, "turned off by the one added after it");
            Assert.That(first.IsActive, Is.True);
            Assert.That(second.IsActive, Is.False);
        });
    }

    [Test]
    public void ASourceMovedFarOff_IsQuieter()
    {
        var hum = AddSource("Hum", new WorldPosition(2, 0, 0));
        Play();
        Frame();
        var near = Loudness();

        hum.Transform.Position = new WorldPosition(20, 0, 0);
        Settle();
        Frame();

        Assert.That(Loudness(), Is.LessThan(near / 4));
    }

    [Test]
    public void APausedGame_IsSilent_ButForWhatPlaysWhilePaused()
    {
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        var menu = AddSource("Menu", WorldPosition.Zero, isSpatial: false);
        menu.GetComponent<AudioSource>().PlaysWhilePaused = true;
        Play();
        Frame();
        var both = Loudness();

        _run.IsPaused = true;
        var paused = Loudness();
        _run.IsPaused = false;
        var resumed = Loudness();

        Assert.Multiple(() =>
        {
            Assert.That(paused, Is.EqualTo(both / 2).Within(both * 0.05), "the menu alone");
            Assert.That(resumed, Is.EqualTo(both).Within(both * 0.05));
            Assert.That(_audio.IsPlaying(hum), Is.True, "paused, not stopped");
        });
    }

    // A pause menu's sound, its entity made once the game is paused, is heard during the pause; the game's own is not.
    [Test]
    public void ASourceComingInDuringThePause_PlaysIfItPlaysWhilePaused()
    {
        Play();
        Frame();
        _run.IsPaused = true;
        var menu = AddSource("Menu", WorldPosition.Zero, isSpatial: false);
        menu.GetComponent<AudioSource>().PlaysWhilePaused = true;
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);

        Frame();
        var paused = Loudness();
        _run.IsPaused = false;
        var resumed = Loudness();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.IsPlaying(menu), Is.True);
            Assert.That(_audio.IsPlaying(hum), Is.True, "begun, waiting for the game to go on");
            Assert.That(resumed, Is.EqualTo(paused * 2).Within(paused * 0.1), "the game's joins it");
        });
    }

    // An entity flung off to no finite place leaves its sound where it was, and the service awake.
    [Test]
    public void ASourceSomewhereNotFinite_StaysHeardWhereItWas()
    {
        var hum = AddSource("Hum", new WorldPosition(5, 0, 0));
        Play();
        Frame();
        var before = Sides();

        hum.Transform.Position = new WorldPosition(double.NaN, 0, 0);
        Settle();
        Frame();
        var after = Sides();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.IsActive, Is.True);
            Assert.That(after.Right, Is.EqualTo(before.Right).Within(1e-4f));
            Assert.That(after.Left, Is.EqualTo(before.Left).Within(1e-4f));
        });
    }

    [Test]
    public void ASourceWhoseEntityIsDisabled_Stops()
    {
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();

        hum.IsEnabled = false;
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.IsPlaying(hum), Is.False);
            Assert.That(Loudness(), Is.Zero);
        });
    }

    [Test]
    public void ASoundThatCannotBeRead_IsSilent()
    {
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        hum.GetComponent<AudioSource>().SoundPath = "Sounds/Missing";

        Play();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.IsPlaying(hum), Is.False);
            Assert.DoesNotThrow(() => _audio.Play(hum));
            Assert.That(_assets.Loads["Sounds/Missing"], Is.EqualTo(1), "tried once");
        });
    }

    [Test]
    public void TheGameStopped_LetsItsSoundGo_AndTheVolumeStays()
    {
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();
        var whole = Loudness();
        _audio.Volume = 0.5f;
        var halved = Loudness();

        _run.Stop();
        _run = null;

        Assert.Multiple(() =>
        {
            Assert.That(halved, Is.EqualTo(whole / 2).Within(whole * 0.02));
            Assert.That(_audio.Engine, Is.Null);
            Assert.That(_audio.Volume, Is.EqualTo(0.5f));
            Assert.Throws<InvalidOperationException>(() => _audio.Play(hum));
        });
    }

    [Test]
    public void ASoundChangedDuringTheGame_PlaysAgain()
    {
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        hum.GetComponent<AudioSource>().SoundPath = null;
        Play();
        Frame();
        var before = Loudness();

        hum.GetComponent<AudioSource>().SoundPath = Hum;
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Zero);
            Assert.That(Loudness(), Is.GreaterThan(0.1f));
        });
    }

    // A processor derived from the engine's in its place plays the scene as the engine's does, its hooks called with the
    // game's engine there; it is changed only while no game plays.
    [Test]
    public void AMainProcessorOfTheGamesOwn_PlaysTheSceneAndIsTold()
    {
        var processor = new CountingAudioProcessor();
        _audio.MainProcessor = processor;
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);

        Play();
        Frame();
        Frame();
        var heard = Loudness();
        var refused = Assert.Throws<InvalidOperationException>(() => _audio.MainProcessor = new AudioProcessor());
        var other = new AudioService(_world, opensDevice: false) { MainProcessor = processor };
        var shared = Assert.Throws<InvalidOperationException>(() => ((IGameService)other).Start(_world.MainScene));
        var playing = _audio.IsPlaying(hum);
        _run.Stop();
        _run = null;

        Assert.Multiple(() =>
        {
            Assert.That(playing, Is.True);
            Assert.That(heard, Is.GreaterThan(0.1f));
            Assert.That(refused, Is.Not.Null);
            Assert.That(shared, Is.Not.Null, "it plays this service's game");
            Assert.That(other.Engine, Is.Null);
            Assert.That(processor.Starts, Is.EqualTo(1));
            Assert.That(processor.Frames, Is.EqualTo(2));
            Assert.That(processor.Stops, Is.EqualTo(1));
            Assert.That(processor.HadTheEngineEachTime, Is.True);
            Assert.That(_audio.MainProcessor, Is.SameAs(processor));
        });
    }

    private Entity AddSource(string name, WorldPosition position, bool isSpatial = true)
    {
        var entity = new Entity(null, name);
        entity.Transform.Position = position;
        entity.AddComponent(new AudioSource { SoundPath = Hum, IsSpatial = isSpatial, Loops = true });
        _world.EntityManager.AddEntity(entity, _world.MainScene);
        Settle();
        return entity;
    }

    // As the editor adds one: to an entity in the scene already.
    private Entity AddListener(string name, WorldPosition position)
    {
        var entity = new Entity(null, name);
        entity.Transform.Position = position;
        _world.EntityManager.AddEntity(entity, _world.MainScene);
        entity.AddComponent(new AudioListener());
        Settle();
        return entity;
    }

    private void Play()
    {
        _run = GameRun.Start(_world.MainScene);
    }

    private void Frame()
    {
        _world.ServiceManager.Update(new AppTime { FrameTime = FrameSeconds });
    }

    private void Settle()
    {
        _world.ForceUpdate();
        _universe.Settle();
    }

    // The loudest sample of a tenth of a second, rendered after another tenth has let every change settle.
    private float Loudness()
    {
        var (left, right) = Sides();
        return Math.Max(left, right);
    }

    private (float Left, float Right) Sides()
    {
        var samples = new float[4800 * 2];
        _audio.Engine.Render(samples, AudioFormat.Default);
        _audio.Engine.Render(samples, AudioFormat.Default);
        float left = 0, right = 0;
        for (var i = 0; i < samples.Length; i += 2)
        {
            left = Math.Max(left, Math.Abs(samples[i]));
            right = Math.Max(right, Math.Abs(samples[i + 1]));
        }

        return (left, right);
    }
}
