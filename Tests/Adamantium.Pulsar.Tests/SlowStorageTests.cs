using System.Diagnostics;
using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>A storage slow to answer holds up its own sound only, which waits in silence where it got to and plays on as
/// its sound comes.</summary>
[TestFixture]
public class SlowStorageTests
{
    private const int Block = 256;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private AudioEngine _engine;
    private GatedStorage _storage;
    private Stopwatch _clock;
    private long _rendered;

    [SetUp]
    public void SetUp()
    {
        _engine = new AudioEngine();
        _storage = new GatedStorage(FlacFiles.Read("long16"));
        _clock = Stopwatch.StartNew();
        _rendered = 0;
    }

    [TearDown]
    public void TearDown()
    {
        // A reader waiting at the gate is let go, or the engine waits for it.
        _storage.Gate.Set();
        _engine.Dispose();
    }

    [Test]
    public void ASlowStorage_HoldsUpOnlyItsOwnSound()
    {
        var slowSound = _engine.AddSound(StreamedSound.Open(_storage));
        _storage.Gate.Reset();
        var slow = _engine.Play(slowSound);
        Assert.That(_storage.Waiting.Wait(Patience), Is.True);

        var other = _engine.Play(_engine.AddSound(StreamedSound.Open(new SoundMemoryStorage(FlacFiles.Read("long16")))));

        RenderUntil(() => _engine.PositionOf(other) > 48000);
        // Yet to begin: not said as buffering, or every play and seek would say it for a moment.
        Assert.That(_engine.PositionOf(slow), Is.Zero);
        Assert.That(_engine.IsBuffering(slow), Is.False);
        Assert.That(_engine.IsBuffering(other), Is.False);
        Assert.That(_engine.StreamGaps, Is.Zero);

        _storage.Gate.Set();
        RenderUntil(() => _engine.PositionOf(slow) > 0);
        Assert.That(_engine.StreamGaps, Is.Zero);
    }

    [Test]
    public void AVoiceThatRanDry_WaitsInSilenceWhereItGotTo_AndPlaysOnAsItsSoundComes()
    {
        var voice = _engine.Play(_engine.AddSound(StreamedSound.Open(_storage)));
        RenderUntil(() => _engine.PositionOf(voice) > 0);
        Assert.That(_engine.IsBuffering(voice), Is.False);

        _storage.Gate.Reset();
        RenderUntil(() => _engine.IsBuffering(voice));
        var stopped = _engine.PositionOf(voice);
        for (var block = 0; block < 20; block++)
        {
            Assert.That(RenderInTime(), Is.All.EqualTo(0f), $"block {block}");
        }

        Assert.That(_engine.PositionOf(voice), Is.EqualTo(stopped));
        Assert.That(_engine.StreamGaps, Is.EqualTo(1));

        _storage.Gate.Set();
        RenderUntil(() => _engine.PositionOf(voice) > stopped);
        Assert.That(RenderInTime(), Has.Some.Not.EqualTo(0f));
        Assert.That(_engine.IsBuffering(voice), Is.False);
    }

    [Test]
    public void APlaybackOfASlowStorage_SaysItIsBuffering_AndPlayingAgain()
    {
        using var playback = new AudioPlayback(_engine);
        var states = new List<AudioPlaybackState>();
        playback.StateChanged += (_, _) =>
        {
            lock (states)
            {
                states.Add(playback.State);
            }
        };
        playback.Open(_storage);
        playback.Play();
        RenderUntil(() => playback.Position > TimeSpan.Zero && playback.State == AudioPlaybackState.Playing);
        lock (states)
        {
            states.Clear();
        }

        _storage.Gate.Reset();
        RenderUntil(() => playback.State == AudioPlaybackState.Buffering);
        _storage.Gate.Set();
        RenderUntil(() => playback.State == AudioPlaybackState.Playing);

        lock (states)
        {
            Assert.That(states, Is.EqualTo(new[] { AudioPlaybackState.Buffering, AudioPlaybackState.Playing }));
        }
    }

    [Test]
    public void LessThanNoThreads_IsRefused() =>
        Assert.That(() => new AudioEngine(new AudioEngineSettings { StreamThreads = -1 }),
            Throws.InstanceOf<ArgumentOutOfRangeException>());

    // A block once its time came, as a device takes them: a reading that keeps up is never left behind.
    private float[] RenderInTime()
    {
        while (_clock.Elapsed.TotalSeconds * 48000 < _rendered * Block)
        {
            Thread.Sleep(1);
        }

        var samples = new float[Block * 2];
        _engine.Render(samples, AudioFormat.Default);
        _rendered++;
        return samples;
    }

    private void RenderUntil(Func<bool> condition)
    {
        while (!condition() && _clock.Elapsed < Patience)
        {
            RenderInTime();
        }

        Assert.That(condition(), Is.True);
    }
}
