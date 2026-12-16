using Adamantium.Mathematics;
using NUnit.Framework;
using Vector3F = Adamantium.Mathematics.Vector3<float>;

namespace Adamantium.Pulsar.Tests;

/// <summary>A spatializer in place of the pan: what it is given of each voice in space, and what is heard of it.</summary>
[TestFixture]
public class SpatializerTests
{
    private const int Rate = 48000;
    private const int Block = AudioEngine.BlockFrames;
    private const float Exact = 1e-5f;

    private AudioEngine _engine;

    [SetUp]
    public void CreateEngine() => _engine = new AudioEngine();

    [TearDown]
    public void DisposeEngine() => _engine.Dispose();

    // A listener turned and tilted: what is above them is told as above, whichever way that is in the world.
    [Test]
    public void AVoicesPlace_IsToldInTheListenersAxes()
    {
        var spatializer = new RecordingSpatializer();
        _engine.SetSpatializer(spatializer);
        _engine.SetListener(new Listener
        {
            Right = new Vector3F(0, 0, -2), Up = new Vector3F(0, -3, 0), Forward = new Vector3F(5, 0, 0),
        });
        _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(new Vector3F(0, 0, -4)) });
        _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(new Vector3F(0, -2, 0)) });
        _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(new Vector3F(1, 0, 0)) });
        _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(Vector3F.Zero) });

        Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(spatializer.Directions, Is.EqualTo(new[]
            {
                new Vector3F(1, 0, 0), new Vector3F(0, 1, 0), new Vector3F(0, 0, 1), Vector3F.Zero,
            }));
            Assert.That(spatializer.Distances, Is.EqualTo(new[] { 4f, 2f, 1f, 0f }));
            Assert.That(spatializer.Voices, Is.Unique);
        });
    }

    // A voice of no place is not given to it.
    [Test]
    public void ItsSamples_AreAsLoudAsHeard_AndItsOutputGoesToTheBus()
    {
        var spatializer = new RecordingSpatializer();
        _engine.SetSpatializer(spatializer);
        var bus = _engine.AddBus(BusId.Master);
        _engine.SetVolume(bus, 0.5f);
        Render(Block);
        _engine.Play(Constant(Rate), new VoiceSettings { Bus = bus, Volume = 0.8f, Spatial = At(new Vector3F(2, 0, 0)) });
        _engine.Play(Constant(Rate), new VoiceSettings { Bus = bus, Pan = -1 });

        var heard = Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(spatializer.Samples[0], Is.All.EqualTo(0.4f).Within(Exact), "its volume, at 2 m");
            Assert.That(spatializer.Samples, Has.Count.EqualTo(1));
            Assert.That(heard[^2], Is.EqualTo((0.4f + 1) * 0.5f).Within(Exact), "with the other voice, by the bus's volume");
            Assert.That(heard[^1], Is.EqualTo(0.4f * 2 * 0.5f).Within(Exact));
        });
    }

    // What its filters still hold of a voice is heard: one that ended amid a block is there one block more, in silence.
    [TestCase(false)]
    [TestCase(true)]
    public void AVoiceEnded_IsGivenABlockOfSilenceMore(bool stopped)
    {
        var spatializer = new RecordingSpatializer();
        _engine.SetSpatializer(spatializer);
        var voice = _engine.Play(Constant(stopped ? Rate : Block + 10), new VoiceSettings { Spatial = At(new Vector3F(0, 0, 1)) });
        Render(Block);
        if (stopped)
        {
            _engine.Stop(voice);
        }

        Render(Block);
        var playedStill = _engine.IsPlaying(voice);
        Render(Block * 3);

        Assert.Multiple(() =>
        {
            Assert.That(playedStill, Is.True);
            Assert.That(_engine.IsPlaying(voice), Is.False);
            Assert.That(spatializer.Samples, Has.Count.EqualTo(3));
            Assert.That(spatializer.Samples[1][5], Is.GreaterThan(0.9f));
            Assert.That(spatializer.Samples[1][^1], Is.Zero.Within(Exact));
            Assert.That(spatializer.Samples[2], Is.All.Zero);
            Assert.That(spatializer.Firsts, Is.EqualTo(new[] { true, false, false }));
        });
    }

    // Silent a while, it begins anew: nothing of the sound before is left.
    [Test]
    public void AVoicePausedAndGoneOn_BeginsAnew()
    {
        var spatializer = new RecordingSpatializer();
        _engine.SetSpatializer(spatializer);
        var voice = _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(new Vector3F(0, 0, 1)) });
        Render(Block);
        _engine.SetPaused(voice, true);
        Render(Block * 6);
        var whilePaused = spatializer.Samples.Count;
        _engine.SetPaused(voice, false);
        Render(Block * 2);

        Assert.Multiple(() =>
        {
            Assert.That(whilePaused, Is.EqualTo(3), "played, turned down, and the silence after");
            Assert.That(spatializer.Firsts, Is.EqualTo(new[] { true, false, false, true, false }));
        });
    }

    // Two of as many as can be, one after the other in one slot: the second does not go on from the first.
    [Test]
    public void AVoiceInAnothersSlot_IsTheFirstOfItsOwn()
    {
        _engine.Dispose();
        _engine = new AudioEngine(new AudioEngineSettings { Voices = 1 });
        var spatializer = new RecordingSpatializer();
        _engine.SetSpatializer(spatializer);
        _engine.Play(Constant(Block), new VoiceSettings { Spatial = At(new Vector3F(0, 0, 1)) });
        Render(Block * 3);
        _engine.Play(Constant(Block), new VoiceSettings { Spatial = At(new Vector3F(0, 0, 1)) });
        Render(Block);

        Assert.That(spatializer.Firsts.Count(first => first), Is.EqualTo(2));
        Assert.That(spatializer.Voices, Is.All.Zero);
    }

    [Test]
    public void WithNone_VoicesArePannedAgain()
    {
        var spatializer = new RecordingSpatializer();
        _engine.SetSpatializer(spatializer);
        _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(new Vector3F(1, 0, 0)) });
        Render(Block);
        _engine.SetSpatializer(null);

        var panned = Render(Block);
        _engine.SetSpatializer(spatializer);
        Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(panned[^2], Is.Zero.Within(Exact));
            Assert.That(panned[^1], Is.EqualTo(1).Within(Exact));
            Assert.That(spatializer.Firsts, Is.EqualTo(new[] { true, true }), "back again, it goes on from nothing");
            Assert.That(_engine.Spatializer, Is.SameAs(spatializer));
        });
    }

    // A game's settings come as its sounds already play: no click is heard as one is set.
    [Test]
    public void SetWhileAVoicePlays_ItComesInAsThePanGoes()
    {
        _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(new Vector3F(1, 0, 0)) });
        Render(Block);
        _engine.SetSpatializer(new RecordingSpatializer());

        var changing = Render(Block);
        var after = Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(changing[0], Is.Zero.Within(0.01f), "on the left there was nothing");
            Assert.That(changing[1], Is.EqualTo(1).Within(0.01f), "on the right it was as loud");
            Assert.That(changing[Block], Is.EqualTo(0.5f).Within(0.01f), "half way");
            Assert.That(changing[^2], Is.EqualTo(1).Within(Exact));
            Assert.That(changing[^1], Is.EqualTo(2).Within(Exact));
            Assert.That(after[0], Is.EqualTo(1).Within(Exact));
            Assert.That(after[1], Is.EqualTo(2).Within(Exact));
        });
    }

    [Test]
    public void OneThatThrows_IsTakenOff_AndTheVoicesArePanned()
    {
        var spatializer = new RecordingSpatializer { Problem = "no such filter" };
        _engine.SetSpatializer(spatializer);
        var voice = _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(new Vector3F(1, 0, 0)) });

        var heard = Render(Block);
        var dropped = _engine.Spatializer;
        spatializer.Problem = null;
        _engine.SetSpatializer(spatializer);
        Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(heard.Where((_, index) => index % 2 == 1), Is.All.EqualTo(1).Within(Exact), "in the same block");
            Assert.That(dropped, Is.Null);
            Assert.That(_engine.ProcessorProblem, Is.EqualTo("no such filter"));
            Assert.That(_engine.IsPlaying(voice), Is.True);
            Assert.That(_engine.Spatializer, Is.SameAs(spatializer), "set again");
            Assert.That(spatializer.Samples, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void AListenerOfNoUpOrForward_IsRefused()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => _engine.SetListener(new Listener { Up = Vector3F.Zero }), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => _engine.SetListener(new Listener { Forward = new Vector3F(0, float.NaN, 0) }),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
        });
    }

    // Begun behind something and come out of it as it is moved; its samples are as loud either way.
    [Test]
    public void HowMuchOfAVoicesWayIsClosed_IsToldToIt()
    {
        var spatializer = new RecordingSpatializer();
        _engine.SetSpatializer(spatializer);
        var place = new VoicePlace { Position = new Vector3F(0, 0, 1), Occlusion = 0.75f };
        var voice = _engine.Play(Constant(Rate), new VoiceSettings { Spatial = new SpatialSettings { Place = place } });
        Render(Block);
        _engine.SetPlace(voice, place with { Occlusion = 0 });
        Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(spatializer.Occlusions, Is.EqualTo(new[] { 0.75f, 0f }));
            Assert.That(spatializer.Samples, Is.All.All.EqualTo(1f).Within(Exact));
        });
    }

    [TestCase(-0.1f)]
    [TestCase(1.1f)]
    [TestCase(float.NaN)]
    public void AnOcclusionOutOfItsRange_IsRefused(float occlusion)
    {
        var voice = _engine.Play(Constant(Rate), new VoiceSettings { Spatial = At(Vector3F.Zero) });

        Assert.That(() => _engine.SetPlace(voice, new VoicePlace { Occlusion = occlusion }),
            Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    private static SpatialSettings At(Vector3F position) => new() { Place = new VoicePlace { Position = position } };

    private SoundId Constant(int frames)
    {
        var samples = new float[frames];
        Array.Fill(samples, 1f);
        return _engine.AddSound(new SoundData(new AudioFormat(Rate, 1), samples));
    }

    private float[] Render(int frames)
    {
        var samples = new float[frames * 2];
        _engine.Render(samples, AudioFormat.Default);
        return samples;
    }
}
