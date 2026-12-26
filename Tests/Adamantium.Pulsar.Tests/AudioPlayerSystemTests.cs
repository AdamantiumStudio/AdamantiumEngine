using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>What the player says to the system, and what it does when the system says that a call takes the sound over
/// or a button is pressed on the lock screen.</summary>
[TestFixture]
public class AudioPlayerSystemTests
{
    private SynchronizationContext _previous;
    private QueuedContext _context;
    private AudioEngine _engine;
    private AudioPlayback _playback;
    private AudioPlayer _player;

    [SetUp]
    public void SetUp()
    {
        _previous = SynchronizationContext.Current;
        _context = new QueuedContext();
        SynchronizationContext.SetSynchronizationContext(_context);
        _engine = new AudioEngine();
        _playback = new AudioPlayback(_engine);
        _player = new AudioPlayer(_playback);
    }

    [TearDown]
    public void TearDown()
    {
        _player.Dispose();
        _playback.Dispose();
        _engine.Dispose();
        SynchronizationContext.SetSynchronizationContext(_previous);
    }

    [Test]
    public void WithNoTrack_NothingIsSaid()
    {
        Assert.That(_player.DescribeNowPlaying(), Is.Null);
    }

    [Test]
    public void ATrackPlaying_IsSaidWithItsTagsPlaceAndRate()
    {
        _player.Tracks.Add(new AudioTrack(new SoundMemoryStorage(PlayerSupportTests.Read("tagged.opus")), "a-file"));
        AddTone("next");
        _player.PlayOrPause();

        var said = _player.DescribeNowPlaying();

        Assert.Multiple(() =>
        {
            Assert.That(said.Title, Is.EqualTo("Утро в лесу"));
            Assert.That(said.Artist, Is.EqualTo("Pulsar Tests"));
            Assert.That(said.Album, Is.EqualTo("Звуки"));
            Assert.That(said.Duration, Is.EqualTo(_player.Duration));
            Assert.That(said.Rate, Is.EqualTo(1));
            Assert.That(said.IsLive, Is.False);
            Assert.That(said.CanPlayNext, Is.True);
        });
    }

    [Test]
    public void Paused_ItIsSaidToStand_WhereItIs()
    {
        AddTone("one");
        _player.PlayOrPause();
        _player.Position = TimeSpan.FromSeconds(2);
        _player.Pause();

        var said = _player.DescribeNowPlaying();

        Assert.That(said.Rate, Is.Zero);
        Assert.That(said.Position, Is.EqualTo(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public void AStationNotPlayed_IsSaidByItsName_AndLive()
    {
        _player.Tracks.Add(new AudioTrack(new Uri("http://127.0.0.1:1/stream"), "Night radio"));
        _player.CurrentTrack = _player.Tracks[0];

        var said = _player.DescribeNowPlaying();

        Assert.That(said.Title, Is.EqualTo("Night radio"));
        Assert.That(said.Artist, Is.Null);
        Assert.That(said.IsLive, Is.True);
        Assert.That(said.Rate, Is.Zero);
    }

    // The two buttons of the lock screen are not one: play does not pause what plays.
    [Test]
    public void ResumeAndPause_DoNothingTwice()
    {
        AddTone("one");
        _player.Resume();
        _player.Resume();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Playing));

        _player.Pause();
        _player.Pause();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Paused));
    }

    [Test]
    public void ACall_PausesWhatPlays_AndItGoesOnAfter()
    {
        AddTone("one");
        _player.PlayOrPause();

        _player.Interrupt();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Paused));

        _player.EndInterruption(letsResume: true);
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Playing));
    }

    [Test]
    public void AnInterruptionTheSystemDoesNotLetResumeAfter_LeavesItPaused()
    {
        AddTone("one");
        _player.PlayOrPause();
        _player.Interrupt();

        _player.EndInterruption(letsResume: false);
        _player.EndInterruption(letsResume: true);

        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Paused));
    }

    [Test]
    public void WhatDidNotPlay_DoesNotBeginAfterACall()
    {
        AddTone("one");
        _player.PlayOrPause();
        _player.PlayOrPause();

        _player.Interrupt();
        _player.EndInterruption(letsResume: true);

        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Paused));
    }

    [Test]
    public void WhatTheUserDidDuringTheCall_Stands()
    {
        AddTone("one");
        AddTone("two");
        _player.PlayOrPause();
        _player.Interrupt();
        _player.Stop();
        _player.EndInterruption(letsResume: true);
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Stopped));

        _player.PlayOrPause();
        _player.Interrupt();
        _player.PlayNext();
        _player.EndInterruption(letsResume: true);
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Stopped));
    }

    // Else the headphones pulled out during a call have the music begin from the loudspeaker after it.
    [Test]
    public void APauseDuringTheCall_Stands()
    {
        AddTone("one");
        _player.PlayOrPause();
        _player.Interrupt();
        _player.Pause();
        _player.EndInterruption(letsResume: true);

        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Paused));
    }

    private void AddTone(string title) =>
        _player.Tracks.Add(new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(5, title)), title));
}
