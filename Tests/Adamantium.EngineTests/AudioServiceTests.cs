using System;
using System.Linq;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Audio;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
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
    private AudioProcessor _processor;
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
        _processor = new AudioProcessor();
        _audio.AttachProcessor(_processor);
        _world.AddService(_audio);
        Settle();
    }

    [TearDown]
    public void StopGame()
    {
        _run?.Stop();
    }

    // The mix's own level of everything goes with the player's, neither undoing the other.
    [Test]
    public void TheMixVolume_GoesWithThePlayersVolume()
    {
        AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();
        var whole = Loudness();
        _audio.Volume = 0.5f;
        _audio.MixVolume = 0.5f;
        var quarter = Loudness();
        _audio.Volume = 1;
        var half = Loudness();

        Assert.Multiple(() =>
        {
            Assert.That(quarter, Is.EqualTo(whole / 4).Within(whole * 0.02));
            Assert.That(half, Is.EqualTo(whole / 2).Within(whole * 0.02));
            Assert.Throws<ArgumentOutOfRangeException>(() => _audio.MixVolume = -1);
        });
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

    // A generated sound is played as any: a voice of its own, made as it plays, heard from where its entity is.
    [Test]
    public void ASourceOfAGeneratedSound_IsHeard_FromWhereItIs()
    {
        var humming = new HummingSound(0.5f);
        _assets.Assets[Hum] = humming;
        var hum = AddSource("Hum", new WorldPosition(5, 0, 0));

        Play();
        Frame();
        var (left, right) = Sides();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.IsPlaying(hum), Is.True);
            Assert.That(humming.Started, Is.EqualTo(1));
            Assert.That(right, Is.GreaterThan(0.05f));
            Assert.That(left, Is.LessThan(right), "from its side");
        });
    }

    // The game's code finds the voice a source plays in - and so its generator -, and none once it stopped.
    [Test]
    public void ASourcesVoice_IsFound_WhileItPlays()
    {
        _assets.Assets[Hum] = new HummingSound(0.5f);
        var hum = AddSource("Hum", WorldPosition.Zero);
        Play();
        Frame();

        var voice = _audio.VoiceOf(hum);
        var generator = _audio.Engine.GeneratorOf<HumGenerator>(voice);
        _audio.Stop(hum);

        Assert.Multiple(() =>
        {
            Assert.That(voice, Is.Not.EqualTo(default(VoiceId)));
            Assert.That(generator, Is.Not.Null);
            Assert.That(_audio.VoiceOf(hum), Is.EqualTo(default(VoiceId)), "stopped");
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

    // Facing -Z, the source at +5 is on the right of a listener at +10, and on the left of one at 0.
    [TestCase(10, true)]
    [TestCase(0, false)]
    public void TheActiveListener_IsWhoHears(double across, bool onTheRight)
    {
        AddSource("Hum", new WorldPosition(5, 0, 0));
        AddListener("Ears", new WorldPosition(across, 0, 0));

        Play();
        Frame();
        var (left, right) = Sides();

        Assert.That(onTheRight ? right : left, Is.GreaterThan((onTheRight ? left : right) * 2));
    }

    // A camera behind a hero looks where the hero does: what the player hears from either is on the same side.
    [Test]
    public void AHerosEars_HearASideAsTheCameraBehindDoes()
    {
        var hero = AddSource("Hero", WorldPosition.Zero, isSpatial: false);
        hero.GetComponent<AudioSource>().PlaysOnStart = false;
        hero.AddComponent(new BoxCollider { Size = new Vector3F(1) });
        var camera = AddCamera(hero);
        camera.SetThirdPersonCamera(hero, Vector3F.Zero, CameraType.ThirdPersonFree, distanceToObject: 1);
        camera.Update(new AppTime());
        AddSource("Hum", new WorldPosition(5, 0, 0));
        Play();
        Frame();
        var (cameraLeft, cameraRight) = Sides();

        hero.AddComponent(new AudioListener());
        Settle();
        Frame();
        var (left, right) = Sides();

        Assert.Multiple(() =>
        {
            Assert.That(cameraLeft > cameraRight * 2 || cameraRight > cameraLeft * 2, $"{cameraLeft} and {cameraRight}");
            Assert.That(left > right, Is.EqualTo(cameraLeft > cameraRight), $"{left} and {right}");
        });
    }

    // On the camera's own entity, it hears as the camera without it would.
    [Test]
    public void ACamerasEars_HearAsTheCameraDoes()
    {
        var camera = AddCamera(null);
        camera.SetFreeCamera(WorldPosition.Zero, new Vector3<double>(3, 0, 1), -Vector3<double>.UnitY);
        camera.Update(new AppTime());
        AddSource("Hum", new WorldPosition(1, 0, 4));
        Play();
        Frame();
        var (cameraLeft, cameraRight) = Sides();

        camera.Owner.AddComponent(new AudioListener());
        Settle();
        Frame();
        var (left, right) = Sides();

        Assert.Multiple(() =>
        {
            Assert.That(cameraLeft > cameraRight * 2 || cameraRight > cameraLeft * 2, $"{cameraLeft} and {cameraRight}");
            Assert.That(left, Is.EqualTo(cameraLeft).Within(1e-3f));
            Assert.That(right, Is.EqualTo(cameraRight).Within(1e-3f));
        });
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

    // A processor derived from the engine's, attached in its place, plays the scene as the engine's does, and is told of
    // the game - started, paused, going on, stopped - with the game's engine there, run in the frames paused too.
    [Test]
    public void AProcessorOfTheGamesOwn_PlaysTheSceneAndIsToldOfTheGame()
    {
        var processor = new CountingAudioProcessor();
        _audio.DetachProcessor(_processor);
        _audio.AttachProcessor(processor);
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);

        Play();
        Frame();
        _run.IsPaused = true;
        Frame();
        _run.IsPaused = false;
        var heard = Loudness();
        var playing = _audio.IsPlaying(hum);
        _run.Stop();
        _run = null;

        Assert.Multiple(() =>
        {
            Assert.That(playing, Is.True);
            Assert.That(heard, Is.GreaterThan(0.1f));
            Assert.That(processor.Told, Is.EqualTo(new[] { "start", "frame", "pause", "frame", "resume", "stop" }));
            Assert.That(processor.HadTheEngineEachTime, Is.True);
        });
    }

    // A source begun behind a wall is heard so at once; come out of it, its way opens over a fifth of a second.
    [Test]
    public void WhatStandsInASourcesWay_IsToldToItsVoice_AndEasedAsItChanges()
    {
        var processor = new OccludingAudioProcessor { Occlusion = 1 };
        _audio.DetachProcessor(_processor);
        _audio.AttachProcessor(processor);
        var ear = AddListener("Ear", new WorldPosition(1, 0, 0));
        AddSource("Hum", new WorldPosition(5, 0, 0));
        Play();
        var spatializer = new OcclusionRecordingSpatializer();
        _audio.Engine.SetSpatializer(spatializer);
        Sides();
        var atFirst = spatializer.Last;
        processor.Occlusion = 0;
        Frame();
        Sides();
        var aFrameOn = spatializer.Last;
        for (var frame = 0; frame < 12; frame++)
            Frame();

        Sides();

        Assert.Multiple(() =>
        {
            Assert.That(atFirst, Is.EqualTo(1));
            Assert.That(aFrameOn, Is.EqualTo(1 - FrameSeconds / 0.2).Within(1e-4));
            Assert.That(spatializer.Last, Is.Zero);
            Assert.That(processor.HeardBy, Is.SameAs(ear));
            Assert.That(processor.AskedOf, Is.EqualTo(new WorldPosition(5, 0, 0)));
        });
    }

    // From its first sample, not from the frame after: a shot's reverberation has its bang.
    [Test]
    public void ASourcesSends_ArePlayedFromItsStart_AndFollowed()
    {
        var processor = new SendingAudioProcessor();
        _audio.DetachProcessor(_processor);
        _audio.AttachProcessor(processor);
        AddListener("Ear", WorldPosition.Zero);
        AddSource("Hum", new WorldPosition(0, 0, 100));
        Play();
        _audio.Engine.Render(new float[AudioEngine.BlockFrames * 2], AudioFormat.Default);
        var atFirst = _audio.Engine.LevelOf(processor.Room).Left;
        processor.Volume = 0;
        Frame();
        Loudness();

        Assert.Multiple(() =>
        {
            Assert.That(atFirst, Is.EqualTo(0.5f).Within(1e-4f), "not turned down by its distance");
            Assert.That(processor.AskedAsItBegins, Is.EqualTo(1));
            Assert.That(_audio.Engine.LevelOf(processor.Room).Left, Is.LessThan(0.2f));
        });
    }

    // With no audio processor attached the game is silent, and asking it to play a source says why.
    [Test]
    public void WithNoProcessor_TheGameIsSilent()
    {
        _audio.DetachProcessor(_processor);
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);

        Play();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(Loudness(), Is.Zero);
            Assert.That(_audio.IsPlaying(hum), Is.False);
            Assert.That(() => _audio.Play(hum), Throws.InvalidOperationException);
        });
    }

    // Detached while the game plays, the processor is stopped and stops what it played; the game's engine plays on.
    [Test]
    public void AProcessorDetachedDuringTheGame_IsStoppedAndStopsWhatItPlayed()
    {
        var processor = new CountingAudioProcessor();
        _audio.DetachProcessor(_processor);
        _audio.AttachProcessor(processor);
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();

        _audio.DetachProcessor(processor);
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(Loudness(), Is.Zero);
            Assert.That(_audio.Engine, Is.Not.Null);
            Assert.That(_audio.IsPlaying(hum), Is.False);
            Assert.That(processor.Told, Is.EqualTo(new[] { "start", "frame", "stop" }));
        });
    }

    // Attached while the game plays, the processor starts at once: the scene's sources heard from the next frame.
    [Test]
    public void AProcessorAttachedDuringTheGame_PlaysAtOnce()
    {
        var processor = new CountingAudioProcessor();
        _audio.DetachProcessor(_processor);
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();
        var before = Loudness();

        _audio.AttachProcessor(processor);
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Zero);
            Assert.That(_audio.IsPlaying(hum), Is.True);
            Assert.That(Loudness(), Is.GreaterThan(0.1f));
            Assert.That(processor.Told, Is.EqualTo(new[] { "start", "frame" }));
        });
    }

    // Attached while the game is paused, the processor starts paused, and goes on with the game.
    [Test]
    public void AProcessorAttachedWhileTheGameIsPaused_StartsPaused()
    {
        var processor = new CountingAudioProcessor();
        _audio.DetachProcessor(_processor);
        AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();
        _run.IsPaused = true;

        _audio.AttachProcessor(processor);
        Frame();
        var whilePaused = Loudness();
        _run.IsPaused = false;

        Assert.Multiple(() =>
        {
            Assert.That(whilePaused, Is.Zero);
            Assert.That(Loudness(), Is.GreaterThan(0.1f));
            Assert.That(processor.Told, Is.EqualTo(new[] { "start", "pause", "frame", "resume" }));
        });
    }

    // One failing to start as it is attached during the game is not attached; the game plays on.
    [Test]
    public void AProcessorFailingToStartOnAttach_IsNotAttached()
    {
        var failing = new CountingAudioProcessor { FailsToStart = true };
        _audio.DetachProcessor(_processor);
        Play();
        Frame();

        Assert.That(() => _audio.AttachProcessor(failing), Throws.InvalidOperationException);

        Assert.Multiple(() =>
        {
            Assert.That(_audio.Processors, Does.Not.Contain(failing));
            Assert.That(_audio.IsActive, Is.True);
            Assert.That(failing.Told, Is.Empty);
        });
    }

    // One attached while the game is paused that fails to pause is stopped - its voices with it - and not attached.
    [Test]
    public void AProcessorFailingToPauseOnAttach_IsStoppedAndNotAttached()
    {
        var failing = new CountingAudioProcessor { FailsToPause = true };
        _audio.DetachProcessor(_processor);
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();
        _run.IsPaused = true;

        Assert.That(() => _audio.AttachProcessor(failing), Throws.InvalidOperationException);
        _run.IsPaused = false;
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.Processors, Does.Not.Contain(failing));
            Assert.That(failing.Told, Is.EqualTo(new[] { "start", "pause", "stop" }));
            Assert.That(_audio.IsPlaying(hum), Is.False);
            Assert.That(Loudness(), Is.Zero);
        });
    }

    // A service whose start failed plays no game: a processor attached to it during the run is not started.
    [Test]
    public void AProcessorAttachedAfterTheStartFailed_IsNotStarted()
    {
        var failing = new CountingAudioProcessor { FailsToStart = true };
        var later = new CountingAudioProcessor();
        _audio.DetachProcessor(_processor);
        _audio.AttachProcessor(failing);
        Play();
        _audio.DetachProcessor(failing);

        _audio.AttachProcessor(later);

        Assert.Multiple(() =>
        {
            Assert.That(_audio.State, Is.EqualTo(GameServiceState.Stopped));
            Assert.That(later.Told, Is.Empty);
        });
    }

    // A processor failing to start leaves its service asleep for the game; the processors that started before it are
    // stopped with the game, it is not.
    [Test]
    public void AProcessorFailingToStart_IsNotStopped_TheOthersAre()
    {
        var telling = new TellingGameProcessor();
        var failing = new CountingAudioProcessor { FailsToStart = true };
        _audio.DetachProcessor(_processor);
        _audio.AttachProcessor(telling);
        _audio.AttachProcessor(failing);

        Play();
        var asleep = !_audio.IsActive;
        _run.Stop();
        _run = null;

        Assert.Multiple(() =>
        {
            Assert.That(asleep, Is.True);
            Assert.That(telling.Told, Is.EqualTo(new[] { "start", "stop" }));
            Assert.That(failing.Told, Is.Empty);
            Assert.That(_audio.Engine, Is.Null);
        });
    }

    // A second audio processor - derived from the engine's, too - would play every source twice: it is refused as it is
    // attached, and the first plays the game alone.
    [Test]
    public void ASecondAudioProcessor_IsRefusedOnAttach()
    {
        var second = new CountingAudioProcessor();
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);

        Assert.That(() => _audio.AttachProcessor(second), Throws.InvalidOperationException);
        Play();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(_audio.Processors, Does.Not.Contain(second));
            Assert.That(_audio.IsPlaying(hum), Is.True);
            Assert.That(second.Told, Is.Empty);
        });
    }

    // Processors that allow multiple of their kind are attached side by side, each told of the game.
    [Test]
    public void ProcessorsAllowingMultiple_AreAttachedSideBySide()
    {
        var first = new TellingGameProcessor();
        var second = new TellingGameProcessor();
        _audio.AttachProcessor(first);
        _audio.AttachProcessor(second);

        Play();
        _run.Stop();
        _run = null;

        Assert.Multiple(() =>
        {
            Assert.That(first.Told, Is.EqualTo(new[] { "start", "stop" }));
            Assert.That(second.Told, Is.EqualTo(new[] { "start", "stop" }));
        });
    }

    // One failing once it took the game - its sources begun - forgets that game: the next plays its sources anew.
    [Test]
    public void AProcessorFailingOnceStarted_PlaysTheNextGameAnew()
    {
        var processor = new CountingAudioProcessor { FailsOnStarted = true };
        _audio.DetachProcessor(_processor);
        _audio.AttachProcessor(processor);
        var hum = AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        var failed = !_audio.IsActive;
        var playingInTheFailedGame = _audio.IsPlaying(hum);
        _run.Stop();

        processor.FailsOnStarted = false;
        Play();
        Frame();

        Assert.Multiple(() =>
        {
            Assert.That(failed, Is.True);
            Assert.That(playingInTheFailedGame, Is.False, "the half-started one plays nothing");
            Assert.That(_audio.IsPlaying(hum), Is.True);
            Assert.That(Loudness(), Is.GreaterThan(0.1f));
        });
    }

    // A processor failing to pause does not keep the game's sound going: the service pauses all the same.
    [Test]
    public void AProcessorFailingToPause_StillPausesTheGamesSound()
    {
        var failing = new CountingAudioProcessor { FailsToPause = true };
        _audio.DetachProcessor(_processor);
        _audio.AttachProcessor(failing);
        AddSource("Hum", WorldPosition.Zero, isSpatial: false);
        Play();
        Frame();
        var before = Loudness();

        _run.IsPaused = true;

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.GreaterThan(0.1f));
            Assert.That(Loudness(), Is.Zero);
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

    private Camera AddCamera(Entity host)
    {
        var camera = new Camera(60, 800, 600, 0.1f, 1000f) { IsActive = true };
        var entity = new Entity(host, "Camera");
        entity.AddComponent(camera);
        if (host == null)
            _world.EntityManager.AddEntity(entity, _world.MainScene);

        Settle();
        camera.Update(new AppTime());
        return camera;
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
