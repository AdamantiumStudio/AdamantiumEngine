using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>A playback that lets its device rest while nothing plays, as on iOS.</summary>
[TestFixture]
public class OutputOnDemandTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private HandOutput _output;
    private AudioPlayback _playback;

    [SetUp]
    public void SetUp()
    {
        _output = new HandOutput();
        _playback = new AudioPlayback(_output, runsOnDemand: true);
    }

    [TearDown]
    public void TearDown() => _playback.Dispose();

    [Test]
    public void TheDevice_RunsFromThePlay_AndNotBeforeIt()
    {
        _playback.Open(Tone(5));
        Assert.That(_output.IsRunning, Is.False);

        PlayOnTheDevice();
    }

    // On an iPad the device takes 0.2 s to open: a window whose button plays would stand still for them.
    [Test]
    public void ThePlay_DoesNotWaitForTheDevice()
    {
        using var opening = new ManualResetEventSlim();
        _output.Opening = opening;
        _playback.Open(Tone(5));

        _playback.Play();
        _playback.Pause();
        _playback.Play();
        Assert.That(_playback.State, Is.EqualTo(AudioPlaybackState.Playing));
        Assert.That(_output.IsRunning, Is.False);

        opening.Set();
        Assert.That(SpinWait.SpinUntil(() => _output.IsRunning, Patience), Is.True);
        Assert.That(_output.Starts, Is.EqualTo(1));
    }

    [Test]
    public void ElsewhereTheDevice_RunsAllTheTime()
    {
        var output = new HandOutput();
        using (var playback = new AudioPlayback(output, runsOnDemand: false))
        {
            Assert.That(output.IsRunning, Is.True);
            playback.Open(Tone(5));
            playback.Play();
            playback.Pause();
            Assert.That(output.Starts, Is.EqualTo(1));
        }

        Assert.That(output.IsRunning, Is.False);
        Assert.That(output.IsDisposed, Is.True);
    }

    [Test]
    public void Paused_TheDeviceStops_AndThePlaceIsHeld()
    {
        _playback.Open(Tone(5));
        PlayOnTheDevice();
        PlayFor(TimeSpan.FromMilliseconds(300));
        _playback.Pause();
        PlayFor(TimeSpan.FromMilliseconds(50));
        var position = _playback.Position;

        Assert.That(SpinWait.SpinUntil(() => !_output.IsRunning, Patience), Is.True);
        Assert.That(_playback.Position, Is.EqualTo(position));

        PlayOnTheDevice();
        PlayFor(TimeSpan.FromMilliseconds(100));
        Assert.That((_playback.Position - position).TotalMilliseconds, Is.EqualTo(100).Within(10));
    }

    // The next track, a pause taken back: the device is not opened anew for them.
    [Test]
    public void AShortPause_LeavesTheDeviceRunning()
    {
        _playback.Open(Tone(5));
        PlayOnTheDevice();

        _playback.Pause();
        _playback.Play();
        _playback.Open(Tone(5));
        _playback.Play();

        Assert.That(_output.Starts, Is.EqualTo(1));
        Assert.That(_output.IsRunning, Is.True);
    }

    [Test]
    public void PlayedToTheEnd_TheDeviceStops()
    {
        _playback.Open(Tone(0.1));
        _playback.Play();

        Assert.That(SpinWait.SpinUntil(PlaysToTheEnd, Patience), Is.True);
        Assert.That(SpinWait.SpinUntil(() => !_output.IsRunning, Patience), Is.True);
    }

    // Dragged along the track on the lock screen: each place takes a voice, which nothing would give back.
    [Test]
    public void SoughtManyTimesWhilePaused_ItDoesNotRunOutOfVoices()
    {
        _playback.Open(Tone(5));
        PlayOnTheDevice();
        PlayFor(TimeSpan.FromMilliseconds(50));
        _playback.Pause();
        Assert.That(SpinWait.SpinUntil(() => !_output.IsRunning, Patience), Is.True);

        for (var step = 0; step < 2 * new AudioEngineSettings().Voices; step++)
        {
            _playback.Seek(TimeSpan.FromMilliseconds(step * 5));
        }

        _playback.Seek(TimeSpan.FromSeconds(3));
        Assert.That(_output.IsRunning, Is.False);
        Assert.That(_playback.State, Is.EqualTo(AudioPlaybackState.Paused));
        Assert.That(_playback.Position, Is.EqualTo(TimeSpan.FromSeconds(3)));
    }

    [Test]
    public void DisposedWhileItPlays_TheDeviceStops()
    {
        _playback.Open(Tone(5));
        PlayOnTheDevice();

        _playback.Dispose();

        Assert.That(_output.IsRunning, Is.False);
        Assert.That(_output.IsDisposed, Is.True);
    }

    private static SoundMemoryStorage Tone(double seconds) => new(WavFiles.Tone(seconds, "tone"));

    private void PlayOnTheDevice()
    {
        _playback.Play();
        Assert.That(SpinWait.SpinUntil(() => _output.IsRunning, Patience), Is.True);
    }

    private bool PlaysToTheEnd()
    {
        _output.Play();
        return _playback.State == AudioPlaybackState.Stopped;
    }

    private void PlayFor(TimeSpan time)
    {
        for (var played = TimeSpan.Zero; played < time; played += TimeSpan.FromMilliseconds(10))
        {
            _output.Play();
        }
    }
}
