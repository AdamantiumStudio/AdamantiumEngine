using Adamantium.Mathematics;
using NUnit.Framework;
using Vector3F = Adamantium.Mathematics.Vector3<float>;

namespace Adamantium.Pulsar.Tests;

/// <summary>Voices that go to other buses beside their own: how loud, how they change, and what is left of them.</summary>
[TestFixture]
public class VoiceSendsTests
{
    private const int Rate = 48000;
    private const int Block = AudioEngine.BlockFrames;
    private const float Exact = 1e-5f;

    private AudioEngine _engine;
    private BusId _dry;
    private BusId _room;

    [SetUp]
    public void CreateEngine()
    {
        _engine = new AudioEngine();
        _dry = _engine.AddBus(BusId.Master);
        _room = _engine.AddBus(BusId.Master);
        _engine.SetMuted(_dry, true);
        Render(Block);
    }

    [TearDown]
    public void DisposeEngine() => _engine.Dispose();

    // Too far to be heard itself, its room is; by its own volume, on both sides alike.
    [TestCase(false)]
    [TestCase(true)]
    public void AVoiceInSpace_IsSentByItsVolume_WhateverItsDistance(bool hasSpatializer)
    {
        if (hasSpatializer)
        {
            _engine.SetSpatializer(new RecordingSpatializer());
        }

        _engine.Play(Constant(Rate, 1), new VoiceSettings
        {
            Bus = _dry, Volume = 0.5f,
            Spatial = new SpatialSettings { Place = new VoicePlace { Position = new Vector3F(1e6f, 0, 0) } },
            Sends = new VoiceSends(new VoiceSend(_room, 0.5f)),
        });

        Assert.That(Render(Block), Is.All.EqualTo(0.25f).Within(Exact));
    }

    [Test]
    public void AVoiceOfTwoChannels_IsSentAsItIs()
    {
        var samples = Enumerable.Range(0, Rate * 2).Select(index => index % 2 == 0 ? 0.2f : 0.6f).ToArray();
        var sound = _engine.AddSound(new SoundData(new AudioFormat(Rate, 2), samples));
        _engine.Play(sound, new VoiceSettings { Bus = _dry, Pan = 1, Sends = new VoiceSends(new VoiceSend(_room, 1)) });

        var heard = Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(heard[^2], Is.EqualTo(0.2f).Within(Exact));
            Assert.That(heard[^1], Is.EqualTo(0.6f).Within(Exact));
        });
    }

    [Test]
    public void AGeneratedVoice_IsSentToo()
    {
        var sound = _engine.AddSound(new MadeSound(() => new SteadyGenerator(0.5f)));
        _engine.Play(sound, new VoiceSettings { Bus = _dry, Sends = new VoiceSends(default, new VoiceSend(_room, 0.5f)) });

        Assert.That(Render(Block), Is.All.EqualTo(0.25f).Within(Exact));
    }

    // A block to change in; to another bus, one more: out of the first before it is heard in the second.
    [Test]
    public void SendsChanged_MoveEvenly()
    {
        var hall = _engine.AddBus(BusId.Master);
        var voice = _engine.Play(Constant(Rate, 1),
            new VoiceSettings { Bus = _dry, Sends = new VoiceSends(new VoiceSend(_room, 1)) });
        Render(Block);

        _engine.SetSends(voice, new VoiceSends(new VoiceSend(_room, 0.5f)));
        var quieter = Render(Block);
        _engine.SetMuted(_room, true);
        _engine.SetSends(voice, new VoiceSends(new VoiceSend(hall, 1)));
        Render(Block);
        var moved = Render(Block);
        var after = Render(Block);
        _engine.SetSends(voice, default);
        var gone = Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(quieter[Block], Is.EqualTo(0.75f).Within(0.01f), "half way");
            Assert.That(quieter[^1], Is.EqualTo(0.5f).Within(Exact));
            Assert.That(moved[0], Is.LessThan(0.01f));
            Assert.That(moved[Block], Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(after, Is.All.EqualTo(1).Within(Exact));
            Assert.That(gone[Block], Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(gone[^1], Is.Zero.Within(Exact));
        });
    }

    // Paused, the send is turned down with the voice and comes back with it.
    [Test]
    public void AVoicePaused_IsNotSent()
    {
        var voice = _engine.Play(Constant(Rate, 1),
            new VoiceSettings { Bus = _dry, Sends = new VoiceSends(new VoiceSend(_room, 1)) });
        Render(Block);
        _engine.SetPaused(voice, true);
        var fading = Render(Block);
        var paused = Render(Block);
        _engine.SetPaused(voice, false);
        Render(Block);

        Assert.Multiple(() =>
        {
            Assert.That(fading[Block], Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(paused, Is.All.Zero);
            Assert.That(Render(Block), Is.All.EqualTo(1).Within(Exact));
        });
    }

    // The bus made in the place of the one removed does not hear who went to that.
    [Test]
    public void ABusRemoved_IsSentToNoMore()
    {
        _engine.Dispose();
        _engine = new AudioEngine(new AudioEngineSettings { Buses = 3 });
        var dry = _engine.AddBus(BusId.Master);
        var room = _engine.AddBus(BusId.Master);
        _engine.SetMuted(dry, true);
        var voice = _engine.Play(Constant(Rate, 1),
            new VoiceSettings { Bus = dry, Sends = new VoiceSends(new VoiceSend(room, 1)) });
        Render(Block);
        _engine.RemoveBus(room);
        Render(Block);
        _engine.AddBus(BusId.Master);

        Assert.Multiple(() =>
        {
            Assert.That(Render(Block), Is.All.Zero);
            Assert.That(_engine.IsPlaying(voice), Is.True);
            Assert.That(() => _engine.SetSends(voice, new VoiceSends(new VoiceSend(room, 1))), Throws.ArgumentException);
            Assert.That(() => _engine.SetSends(voice, new VoiceSends(new VoiceSend(room, 0))), Throws.Nothing);
            Assert.That(() => _engine.SetSends(voice, new VoiceSends(new VoiceSend(dry, float.NaN))),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
        });
    }

    // A voice in the place of one that ended goes nowhere but where it is told.
    [Test]
    public void AVoiceInAnothersSlot_HasNoneOfItsSends()
    {
        _engine.Dispose();
        _engine = new AudioEngine(new AudioEngineSettings { Voices = 1 });
        var dry = _engine.AddBus(BusId.Master);
        var room = _engine.AddBus(BusId.Master);
        _engine.SetMuted(dry, true);
        _engine.Play(Constant(Block, 1), new VoiceSettings { Bus = dry, Sends = new VoiceSends(new VoiceSend(room, 1)) });
        Render(Block * 3);
        var second = _engine.Play(Constant(Rate, 1), new VoiceSettings { Bus = dry });

        Assert.Multiple(() =>
        {
            Assert.That(second, Is.Not.EqualTo(default(VoiceId)));
            Assert.That(Render(Block), Is.All.Zero);
        });
    }

    // Sent elsewhere from its first sample, not only once the last voice's send has died away.
    [Test]
    public void AVoiceInAnothersSlot_IsSentFromItsBeginning()
    {
        _engine.Dispose();
        _engine = new AudioEngine(new AudioEngineSettings { Voices = 1 });
        var dry = _engine.AddBus(BusId.Master);
        var room = _engine.AddBus(BusId.Master);
        var other = _engine.AddBus(BusId.Master);
        _engine.SetMuted(dry, true);
        _engine.Play(Constant(Block, 1), new VoiceSettings { Bus = dry, Sends = new VoiceSends(new VoiceSend(room, 1)) });
        Render(Block * 3);
        _engine.Play(Constant(Rate, 1), new VoiceSettings { Bus = dry, Sends = new VoiceSends(new VoiceSend(other, 1)) });

        Assert.That(Render(Block), Is.All.EqualTo(1).Within(Exact));
    }

    private SoundId Constant(int frames, int channels)
    {
        var samples = new float[frames * channels];
        Array.Fill(samples, 1f);
        return _engine.AddSound(new SoundData(new AudioFormat(Rate, channels), samples));
    }

    private float[] Render(int frames)
    {
        var samples = new float[frames * 2];
        _engine.Render(samples, AudioFormat.Default);
        return samples;
    }
}
