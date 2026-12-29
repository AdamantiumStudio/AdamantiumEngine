using System.ComponentModel;
using System.Diagnostics;
using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>The player with stations - a station on this computer, through an engine rendered here about as fast as it
/// plays: what a station is, its song, its connecting, its drops and what goes wrong with it.</summary>
[TestFixture]
public class AudioPlayerStationTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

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

    // Unnamed, its name as the station says it; its song, no length, what is buffered; repeat is not of it.
    [Test]
    public void AStation_Plays_AndSaysWhatItIs()
    {
        using var station = new StationServer(ReadMp3());
        _player.Tracks.Add(new AudioTrack(station.Address));

        _player.PlayOrPause();
        Assert.That(_player.IsLive, Is.True);
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Connecting));
        Assert.That(_player.TrackTitle, Is.EqualTo("127.0.0.1"));
        RenderInTimeUntil(() => _player.IsPlaying && _player.StreamTitle != null);

        Assert.That(_player.TrackTitle, Is.EqualTo("Test Radio"));
        Assert.That(_player.StreamTitle, Is.EqualTo("Artist - First Song"));
        Assert.That(_player.Info.IsLive, Is.True);
        Assert.That(_player.Info.Codec, Is.EqualTo("MP3"));
        Assert.That(_player.Duration, Is.EqualTo(TimeSpan.Zero));
        Assert.That(_player.Buffered, Is.GreaterThan(TimeSpan.Zero));
        Assert.That(_player.ChangeRepeatCommand.CanExecute(), Is.False);
        Assert.That(_player.PlayPreviousCommand.CanExecute(), Is.False,
            "no track before it, and no beginning to go back to");
        Assert.That(_player.HasFailed, Is.False);

        // Stopped, its song is over by the time it plays again.
        _player.Stop();
        Assert.That(_player.StreamTitle, Is.Null);
    }

    // The song goes before the player says it stopped: the lock screen, told of it then, is told that nothing plays.
    [Test]
    public void ClosedWhileAStationPlays_TheSystemIsNotToldThatItPlays()
    {
        using var station = new StationServer(ReadMp3());
        _player.Tracks.Add(new AudioTrack(station.Address));
        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.IsPlaying && _player.StreamTitle != null);
        var rate = -1.0;
        _player.PropertyChanged += ReadRate;

        _player.Close();

        Assert.That(rate, Is.Zero);

        void ReadRate(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AudioPlayer.StreamTitle))
                rate = _player.DescribeNowPlaying().Rate;
        }
    }

    // Stopped and played by hand, a station the list went on to is the one chosen: not answering, it is said, and the
    // player stays on it.
    [Test]
    public void AStationTheListWentOnTo_PlayedByHand_IsNotPassedBy()
    {
        using var station = new StationServer(ReadMp3()) { Answers = 0 };
        var track = new AudioTrack(station.Address);
        _player.Tracks.Add(MakeTone("one", 0.2));
        _player.Tracks.Add(track);
        _player.Tracks.Add(MakeTone("two", 1));
        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.CurrentTrack == track);

        _player.Stop();
        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.HasFailed);

        Assert.That(_player.CurrentTrack, Is.SameAs(track));
        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.Unreachable));
    }

    // Read once listed, as a file is: its name, codec and bitrate; the stations of the list counted.
    [Test]
    public void AListedStation_IsRead()
    {
        using var station = new StationServer(ReadMp3());
        var track = new AudioTrack(station.Address);
        var named = new AudioTrack(station.Address, "My station");
        _player.Tracks.Add(MakeTone("one", 0.2));
        _player.Tracks.Add(track);
        _player.Tracks.Add(named);

        RunUntil(() => _player.InfoOf(track) != null && _player.InfoOf(named) != null);

        // The name the station says, where it was given none; the name it was given stays.
        Assert.That(_player.TitleOf(track), Is.EqualTo("Test Radio"));
        Assert.That(_player.TitleOf(named), Is.EqualTo("My station"));
        Assert.That(_player.InfoOf(track).Codec, Is.EqualTo("MP3"));
        Assert.That(_player.InfoOf(track).Bitrate, Is.EqualTo(128000));
        Assert.That(_player.TrackCount, Is.EqualTo(3));
        Assert.That(_player.StationCount, Is.EqualTo(2));
    }

    // Play while it connects ends the wait, as Stop does.
    [Test]
    public void AStationConnecting_IsStoppedByPlay()
    {
        using var station = new StationServer(ReadMp3()) { SendsNothing = true };
        _player.Tracks.Add(new AudioTrack(station.Address));

        _player.PlayOrPause();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Connecting));

        _player.PlayOrPause();
        _context.Run();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Stopped));
    }

    // Said by its problem, and passed by from now on, as a broken file is: the list that went on to it goes on past it.
    [Test]
    public void AStationThatDoesNotAnswer_IsSaid_AndPassedBy()
    {
        using var station = new StationServer(ReadMp3()) { Answers = 0 };
        var track = new AudioTrack(station.Address, "My station");
        var last = MakeTone("two", 1);
        _player.Tracks.Add(MakeTone("one", 0.2));
        _player.Tracks.Add(track);
        _player.Tracks.Add(last);

        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.CurrentTrack == track);
        RenderInTimeUntil(() => _player.CurrentTrack == last && _player.IsPlaying);

        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.Unreachable));
        Assert.That(_player.FailedTrack, Is.SameAs(track));
        Assert.That(_player.FailedTrackTitle, Is.EqualTo("My station"));
        Assert.That(_player.CannotRead(track), Is.True);
    }

    // Chosen by hand, one that does not answer is said, and the player stays on it.
    [Test]
    public void AStationChosenThatDoesNotAnswer_IsSaid()
    {
        using var station = new StationServer(ReadMp3()) { Answers = 0 };
        var track = new AudioTrack(station.Address, "My station");
        _player.Tracks.Add(track);
        _player.Tracks.Add(MakeTone("two", 1));

        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.HasFailed);

        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.Unreachable));
        Assert.That(_player.FailedTrack, Is.SameAs(track));
        Assert.That(_player.CurrentTrack, Is.SameAs(track));
    }

    // Back, it is played again: what was said of it is closed, and it is passed by no more.
    [Test]
    public void AStationBackAfterItDidNotAnswer_PlaysAgain()
    {
        using var station = new StationServer(ReadMp3());
        var track = new AudioTrack(station.Address);
        _player.Tracks.Add(track);
        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.IsPlaying);
        _player.Stop();
        station.Answers = station.Connections;
        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.HasFailed);
        Assert.That(_player.CannotRead(track), Is.True);

        station.Answers = int.MaxValue;
        _player.PlayOrPause();

        Assert.That(_player.HasFailed, Is.False);
        RenderInTimeUntil(() => _player.IsPlaying);
        Assert.That(_player.CannotRead(track), Is.False);
        Assert.That(_player.HasFailed, Is.False);
    }

    [Test]
    public void AnAacStation_IsSaid()
    {
        using var station = new StationServer(ReadMp3()) { ContentType = "audio/aac" };
        _player.Tracks.Add(new AudioTrack(station.Address));

        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.HasFailed);

        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.Aac));
    }

    // A file that can not be played says no problem of a station's.
    [Test]
    public void AFileThatCanNotBePlayed_HasNoProblemOfAStation()
    {
        using var station = new StationServer(ReadMp3()) { ContentType = "audio/aac" };
        _player.Tracks.Add(new AudioTrack(station.Address));
        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.HasFailed);
        var broken = new AudioTrack(new SoundMemoryStorage([1, 2, 3, 4]), "broken");
        _player.Tracks.Add(broken);

        _player.CurrentTrack = broken;

        Assert.That(_player.FailedTrack, Is.SameAs(broken));
        Assert.That(_player.Problem, Is.EqualTo(AudioPlaybackProblem.None));
    }

    // Dropped, it is connected to again while what came plays on: the try it is at is said, then that it is back. Not
    // listed before it plays: a listed station is read by a connection of its own, which the drop could take.
    [Test]
    public void AStationThatDrops_IsConnectedToAgain()
    {
        using var station = new StationServer(ReadMp3()) { DropAfter = 200_000, Drops = 1 };
        var track = new AudioTrack(station.Address);
        _player.CurrentTrack = track;

        _player.PlayOrPause();
        RenderInTimeUntil(() => _player.IsReconnecting);

        Assert.That(_player.ReconnectAttempt, Is.EqualTo(1));
        Assert.That(_player.ReconnectAttempts, Is.EqualTo(5));
        Assert.That(_player.IsPlaying, Is.True);
        RenderInTimeUntil(() => !_player.IsReconnecting);
        Assert.That(_player.IsPlaying, Is.True);
        Assert.That(_player.HasFailed, Is.False);
    }

    // However long it was listened to: a station has no beginning to go back to.
    [Test]
    public void PreviousOnAStation_PlaysTheTrackBefore()
    {
        using var station = new StationServer(ReadMp3());
        var file = MakeTone("one", 1);
        var live = new AudioTrack(station.Address);
        _player.Tracks.Add(file);
        _player.Tracks.Add(live);
        _player.CurrentTrack = live;
        _player.PlayOrPause();
        RenderInTimeUntil(() => _playback.Position > TimeSpan.FromSeconds(3.2));
        _player.PlayOrPause();
        _context.Run();
        Assert.That(_player.Position, Is.GreaterThan(TimeSpan.FromSeconds(3)));

        _player.PlayPrevious();

        Assert.That(_player.CurrentTrack, Is.SameAs(file));
        Assert.That(_player.IsLive, Is.False);
    }

    [Test]
    public void AStation_IsAtAnHttpAddress()
    {
        Assert.Throws<ArgumentException>(() => _ = new AudioTrack(new Uri("ftp://example.com/stream")));
        Assert.That(new AudioTrack(new Uri("https://example.com/stream")).Name, Is.EqualTo("example.com"));
    }

    private static AudioTrack MakeTone(string title, double seconds) =>
        new(new SoundMemoryStorage(WavFiles.Tone(seconds, title)), title);

    private static byte[] ReadMp3()
    {
        using var resource = typeof(AudioPlayerStationTests).Assembly.GetManifestResourceStream("mp3.cbr128.mp3");
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }

    private void RunUntil(Func<bool> condition)
    {
        var waited = SpinWait.SpinUntil(() =>
        {
            _context.Run();
            return condition();
        }, Patience);
        Assert.That(waited, Is.True);
    }

    private void RenderInTimeUntil(Func<bool> condition)
    {
        var block = new float[2 * 480];
        var clock = Stopwatch.StartNew();
        while (!condition() && clock.Elapsed < Patience)
        {
            _engine.Render(block, AudioFormat.Default);
            _ = _playback.State;
            _context.Run();
            Thread.Sleep(5);
        }

        Assert.That(condition(), Is.True);
    }
}
