using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>The player's list and buttons, with no view, through an engine rendered here a block at a time; what the
/// player is told on its thread is run by the test.</summary>
[TestFixture]
public class AudioPlayerTests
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

    [Test]
    public void WhatEachTrackIs_IsReadOnceListed()
    {
        var told = new List<AudioTrack>();
        _player.TrackInfoChanged += (_, track) => told.Add(track);
        var tracks = Add(("one", 0.3), ("two", 0.5));

        RunUntil(() => tracks.All(track => _player.InfoOf(track) != null));

        Assert.That(tracks.Select(_player.NumberOf), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(_player.TitleOf(tracks[0]), Is.EqualTo("one"));
        Assert.That(_player.InfoOf(tracks[1]).Duration.TotalSeconds, Is.EqualTo(0.5).Within(0.001));
        Assert.That(_player.InfoOf(tracks[1]).Codec, Is.EqualTo("WAV"));
        Assert.That(_player.TotalDuration.TotalSeconds, Is.EqualTo(0.8).Within(0.001));
        Assert.That(told, Does.Contain(tracks[0]).And.Contain(tracks[1]).And.Contain(null));
    }

    // Nothing is kept of a track off the list; the tracks left are numbered anew.
    [Test]
    public void ATrackTakenOffTheList_IsForgotten()
    {
        var tracks = Add(("one", 0.2), ("two", 0.2), ("three", 0.2));
        RunUntil(() => tracks.All(track => _player.InfoOf(track) != null));

        _player.Remove(tracks[1]);

        Assert.That(_player.InfoOf(tracks[1]), Is.Null);
        Assert.That(_player.NumberOf(tracks[2]), Is.EqualTo(2));
        Assert.That(_player.TotalDuration.TotalSeconds, Is.EqualTo(0.4).Within(0.001));
    }

    // Locked when the list was read, free when chosen: it plays, and is no longer passed by.
    [Test]
    public void ATrackThatCouldNotBeReadAndThenOpens_IsReadable()
    {
        var storage = new FailingStorage(WavFiles.Tone(0.2, "one")) { Fails = true };
        var track = new AudioTrack(storage, "one");
        _player.Tracks.Add(track);
        RunUntil(() => _player.CannotRead(track));
        storage.Fails = false;

        _player.CurrentTrack = track;

        Assert.That(_player.CannotRead(track), Is.False);
    }

    // The title of the one that failed stays while it is said, though another is chosen.
    [Test]
    public void TheFailedTrackTitle_StaysAfterAnotherIsChosen()
    {
        using var engine = new AudioEngine(new AudioEngineSettings { Voices = 1 });
        using var playback = new AudioPlayback(engine);
        using var player = new AudioPlayer(playback);
        player.Tracks.Add(new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(2, "A song")), "a-file"));
        player.PlayOrPause();
        player.Position = TimeSpan.FromSeconds(1);
        Assert.That(player.FailedTrackTitle, Is.EqualTo("A song"));

        player.CurrentTrack = null;

        Assert.That(player.FailedTrackTitle, Is.EqualTo("A song"));
    }

    // Made where no thread waits to be told: the files listed are read there and then; a station waits to be played.
    [Test]
    public void APlayerMadeWithNoContext_ReadsTheFilesAtOnce()
    {
        SynchronizationContext.SetSynchronizationContext(null);
        using var player = new AudioPlayer(_playback);
        var track = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(0.2, "one")), "one");
        var station = new AudioTrack(new Uri("http://127.0.0.1:1/stream"));

        player.Tracks.Add(track);
        player.Tracks.Add(station);

        Assert.That(player.InfoOf(track), Is.Not.Null);
        Assert.That(player.InfoOf(station), Is.Null);
        Assert.That(player.CannotRead(station), Is.False);
    }

    // Its name until its tags are read; their title once they are.
    [Test]
    public void TheTitle_IsOfTheTags()
    {
        var track = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(0.2, "A song")), "a-file");
        Assert.That(_player.TitleOf(track), Is.EqualTo("a-file"));
        _player.Tracks.Add(track);

        _player.CurrentTrack = track;

        Assert.That(_player.TrackTitle, Is.EqualTo("A song"));
        Assert.That(_player.TitleOf(track), Is.EqualTo("A song"));
    }

    [Test]
    public void PlayWithNothingChosen_PlaysTheFirst()
    {
        var tracks = Add(("one", 1), ("two", 1));

        _player.PlayOrPause();
        _context.Run();

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Playing));
        Assert.That(_player.IsPlaying, Is.True);
        Assert.That(_player.Info.Tags.Title, Is.EqualTo("one"));
        Assert.That(_player.Duration, Is.EqualTo(TimeSpan.FromSeconds(1)));
    }

    [Test]
    public void PlayAgain_Pauses_AndGoesOn()
    {
        Add(("one", 1));
        _player.PlayOrPause();

        _player.PlayOrPause();
        _context.Run();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Paused));

        _player.PlayOrPause();
        _context.Run();
        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Playing));
    }

    // Repeat off: the next, and after the last nothing. Nothing shows the player: the list goes on all the same.
    [Test]
    public void AnEndedTrack_IsFollowedByTheNext()
    {
        var tracks = Add(("one", 0.2), ("two", 0.2));
        _player.PlayOrPause();

        RenderUntil(() => _player.CurrentTrack == tracks[1] && _player.IsPlaying);
        RenderUntil(() => _player.State == AudioPlaybackState.Stopped);

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
        Assert.That(_player.Position, Is.EqualTo(TimeSpan.Zero));
    }

    // As players do: the track playing, taken off, plays on to its end, and the list goes on from where it was.
    [Test]
    public void ThePlayingTrackTakenOff_PlaysOn_ThenTheOneInItsPlace()
    {
        var tracks = Add(("one", 0.2), ("two", 0.4), ("three", 0.2));
        _player.CurrentTrack = tracks[1];
        _player.PlayOrPause();
        _context.Run();

        Assert.That(_player.Remove(tracks[1]), Is.True);

        Assert.That(_player.Tracks, Is.EqualTo(new[] { tracks[0], tracks[2] }));
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
        Assert.That(_player.IsPlaying, Is.True);
        RenderUntil(() => _player.CurrentTrack == tracks[2] && _player.IsPlaying);
    }

    // As a list view does when its chosen row goes: it chooses nothing, and that does not stop the track.
    [Test]
    public void NothingChosenForATrackJustTakenOff_DoesNotStopIt()
    {
        var tracks = Add(("one", 5), ("two", 5));
        _player.CurrentTrack = tracks[0];
        _player.PlayOrPause();
        _context.Run();
        _player.Tracks.Remove(tracks[0]);
        var told = new List<string>();
        _player.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        _player.CurrentTrack = null;

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));
        Assert.That(told, Does.Contain(nameof(AudioPlayer.CurrentTrack)), "a view that chose nothing is told back");
        Assert.That(_player.IsPlaying, Is.True);
        _player.PlayNext();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
    }

    [Test]
    public void NextAndPrevious_OfATrackTakenOff_AreAroundWhereItWas()
    {
        var tracks = Add(("one", 5), ("two", 5), ("three", 5));
        _player.CurrentTrack = tracks[1];
        _player.Remove(tracks[1]);

        _player.PlayPrevious();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));

        _player.CurrentTrack = tracks[2];
        _player.Remove(tracks[2]);
        _player.PlayNext();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]), "after the last, the first");
    }

    // Its neighbour is a track, not a place: the list changing before it does not move where the list goes on.
    [Test]
    public void TheListChangingAfterATrackIsTakenOff_GoesOnFromItsNeighbour()
    {
        var tracks = Add(("one", 5), ("two", 5), ("three", 5), ("four", 5));
        _player.CurrentTrack = tracks[1];
        _player.Remove(tracks[1]);
        _player.Remove(tracks[0]);

        _player.PlayNext();

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[2]));
    }

    [Test]
    public void TheOnlyTrackTakenOff_IsNotRepeated()
    {
        var tracks = Add(("one", 0.2));
        _player.Repeat = AudioRepeat.List;
        _player.PlayOrPause();
        _context.Run();

        _player.Remove(tracks[0]);

        RenderUntil(() => _player.State == AudioPlaybackState.Stopped);
        Assert.That(_player.Tracks, Is.Empty);
    }

    [Test]
    public void ATrackNotListed_IsNotTakenOff()
    {
        var tracks = Add(("one", 1));

        Assert.That(_player.IsListed(tracks[0]), Is.True);
        Assert.That(_player.Remove(new AudioTrack("elsewhere.wav")), Is.False);
        Assert.That(_player.IsListed(null), Is.False);
    }

    // The list starts again from its beginning.
    [Test]
    public void RepeatingTheList_GoesBackToTheFirst()
    {
        var tracks = Add(("one", 0.2), ("two", 0.2));
        _player.Repeat = AudioRepeat.List;
        _player.CurrentTrack = tracks[1];
        _player.PlayOrPause();

        RenderUntil(() => _player.CurrentTrack == tracks[0] && _player.IsPlaying);
    }

    [Test]
    public void RepeatingTheTrack_PlaysItAgain()
    {
        var tracks = Add(("one", 0.2), ("two", 0.2));
        _player.Repeat = AudioRepeat.Track;
        var ended = 0;
        _playback.Ended += (_, _) => ended++;
        _player.PlayOrPause();

        RenderUntil(() => ended == 2);

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));
        Assert.That(_player.IsPlaying, Is.True);
    }

    [Test]
    public void Repeat_GoesOffListTrackOff()
    {
        _player.ChangeRepeat();
        Assert.That(_player.Repeat, Is.EqualTo(AudioRepeat.List));
        _player.ChangeRepeat();
        Assert.That(_player.Repeat, Is.EqualTo(AudioRepeat.Track));
        _player.ChangeRepeat();
        Assert.That(_player.Repeat, Is.EqualTo(AudioRepeat.Off));
    }

    // Next wraps; previous, in the first seconds, goes back, and later starts the track again.
    [Test]
    public void NextAndPrevious_GoAlongTheList()
    {
        var tracks = Add(("one", 5), ("two", 5), ("three", 5));
        _player.CurrentTrack = tracks[2];

        _player.PlayNext();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));

        _player.CurrentTrack = tracks[1];
        _player.PlayPrevious();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));

        _player.Position = TimeSpan.FromSeconds(4);
        _player.PlayPrevious();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));
        Assert.That(_playback.Position, Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public void ChoosingAnotherWhilePlaying_PlaysIt()
    {
        var tracks = Add(("one", 2), ("two", 2));
        _player.PlayOrPause();

        _player.CurrentTrack = tracks[1];
        _context.Run();

        Assert.That(_player.IsPlaying, Is.True);
        Assert.That(_player.Info.Tags.Title, Is.EqualTo("two"));
    }

    // A double click on a row: from its beginning, though it is the one playing.
    [Test]
    public void ATrackPlayed_PlaysFromItsBeginning()
    {
        var tracks = Add(("one", 3), ("two", 3));
        _player.PlayOrPause();
        _player.Position = TimeSpan.FromSeconds(2);

        _player.Play(tracks[0]);
        Assert.That(_playback.Position, Is.EqualTo(TimeSpan.Zero));
        Assert.That(_player.IsPlaying, Is.True);

        _player.Play(tracks[1]);
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
        Assert.That(_player.IsPlaying, Is.True);
    }

    // Shuffled: each once, the current first.
    [Test]
    public void AShuffledList_PlaysEachOnce()
    {
        var tracks = Add(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1));
        _player.CurrentTrack = tracks[2];
        _player.IsShuffled = true;

        var played = new List<AudioTrack> { _player.CurrentTrack };
        for (var step = 0; step < 4; step++)
        {
            _player.PlayNext();
            played.Add(_player.CurrentTrack);
        }

        Assert.That(played[0], Is.SameAs(tracks[2]));
        Assert.That(played, Is.EquivalentTo(tracks));
    }

    // A track added to a shuffled list goes among those still to play: none played comes again before the rest.
    [Test]
    public void AShuffledListGrownWhilePlaying_PlaysNoTrackTwice()
    {
        var tracks = Add(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1));
        _player.CurrentTrack = tracks[2];
        _player.IsShuffled = true;
        var played = new List<AudioTrack> { _player.CurrentTrack };
        for (var step = 0; step < 2; step++)
        {
            _player.PlayNext();
            played.Add(_player.CurrentTrack);
        }

        var added = Add(("6", 1))[0];
        var next = new List<AudioTrack>();
        for (var step = 0; step < 3; step++)
        {
            _player.PlayNext();
            next.Add(_player.CurrentTrack);
        }

        Assert.That(next, Is.EquivalentTo(tracks.Except(played).Append(added)));
    }

    // The track playing, taken off a shuffled list: the list goes on from where it was in the shuffled order, and a track
    // added meanwhile comes among those still to play.
    [Test]
    public void ThePlayingTrackTakenOffAShuffledList_GoesOnWithTheRest()
    {
        var tracks = Add(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1));
        _player.CurrentTrack = tracks[2];
        _player.IsShuffled = true;
        var played = new List<AudioTrack> { _player.CurrentTrack };
        for (var step = 0; step < 2; step++)
        {
            _player.PlayNext();
            played.Add(_player.CurrentTrack);
        }

        _player.Remove(_player.CurrentTrack);
        var added = Add(("6", 1))[0];
        var next = new List<AudioTrack>();
        for (var step = 0; step < 3; step++)
        {
            _player.PlayNext();
            next.Add(_player.CurrentTrack);
        }

        Assert.That(next, Is.EquivalentTo(tracks.Except(played).Append(added)));
    }

    // Shuffled anew after the track playing was taken off, the list goes on from the start of the new order: no track is
    // passed by.
    [Test]
    public void ShuffledAfterTheTrackPlayingWasTakenOff_PlaysEveryOtherTrack()
    {
        var tracks = Add(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1));
        _player.CurrentTrack = tracks[1];
        _player.Remove(tracks[1]);

        _player.IsShuffled = true;
        var next = new List<AudioTrack>();
        for (var step = 0; step < 4; step++)
        {
            _player.PlayNext();
            next.Add(_player.CurrentTrack);
        }

        Assert.That(next, Is.EquivalentTo(tracks.Where(track => track != tracks[1])));
    }

    // One track listed twice is played at each of its places, and the list ends after the last: the player goes on from
    // the place it plays, not from the first place of that track.
    [Test]
    public void ATrackListedTwice_IsPlayedAtEachPlace_AndTheListEnds()
    {
        var tracks = Add(("one", 0.2), ("two", 0.2));
        _player.Tracks.Add(tracks[0]);
        var ended = 0;
        _playback.Ended += (_, _) => ended++;
        _player.PlayOrPause();

        RenderUntil(() => _player.State == AudioPlaybackState.Stopped && ended == 3);

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));
        Assert.That(_player.PlayPreviousCommand.CanExecute(), Is.True);
        _player.PlayPrevious();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]), "before the second place is the track between");
    }

    // Next and previous, by hand, go along the places of a track listed twice too.
    [Test]
    public void NextAndPrevious_GoAlongATrackListedTwice()
    {
        var tracks = Add(("one", 5), ("two", 5));
        _player.Tracks.Add(tracks[0]);
        var three = Add(("three", 5))[0];
        _player.CurrentTrack = tracks[0];

        _player.PlayNext();
        _player.PlayNext();
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));
        _player.PlayNext();

        Assert.That(_player.CurrentTrack, Is.SameAs(three));
    }

    // The track playing taken off, then the one that took its place: the list goes on from the one after.
    [Test]
    public void ThePlayingTrackAndTheOneInItsPlaceTakenOff_GoOnFromTheNext()
    {
        var tracks = Add(("1", 5), ("2", 5), ("3", 5), ("4", 5));
        _player.CurrentTrack = tracks[1];
        _player.Remove(tracks[1]);

        _player.Remove(tracks[2]);

        _player.PlayNext();

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[3]));
    }

    // The track playing taken off, then the one before its place: previous is the one before that.
    [Test]
    public void ThePlayingTrackAndTheOneBeforeTakenOff_PreviousIsTheOneBeforeThat()
    {
        var tracks = Add(("1", 5), ("2", 5), ("3", 5), ("4", 5));
        _player.CurrentTrack = tracks[2];
        _player.Remove(tracks[2]);

        _player.Remove(tracks[1]);
        _player.PlayPrevious();

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[0]));
    }

    // In a shuffled list too: the track playing taken off, then the one to come after it, the list goes on with the
    // next in the shuffled order.
    [Test]
    public void TakenOffTwiceFromAShuffledList_GoesOnWithTheNextInTheOrder()
    {
        var tracks = Add(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1));
        _player.CurrentTrack = tracks[0];
        _player.IsShuffled = true;
        var order = new List<AudioTrack> { tracks[0] };
        order.AddRange(PlayNextFour());
        _player.CurrentTrack = order[1];

        _player.Remove(order[1]);
        _player.Remove(order[2]);
        _player.PlayNext();

        Assert.That(_player.CurrentTrack, Is.SameAs(order[3]));
    }

    // Shuffle set on again changes nothing: the order to come stays.
    [Test]
    public void ShuffleSetAgain_KeepsTheOrder()
    {
        var tracks = Add(("1", 1), ("2", 1), ("3", 1), ("4", 1), ("5", 1));
        _player.CurrentTrack = tracks[0];
        _player.IsShuffled = true;
        var first = PlayNextFour();
        _player.CurrentTrack = tracks[0];

        _player.IsShuffled = true;

        Assert.That(PlayNextFour(), Is.EqualTo(first));
    }

    // Two tracks that say the same - untagged tones of one length - are each told as they open.
    [Test]
    public void TracksThatSayTheSame_AreEachToldAsTheyOpen()
    {
        var one = new AudioTrack(new SoundMemoryStorage(WavFiles.Floats(48000, 2, new float[9600])), "one");
        var two = new AudioTrack(new SoundMemoryStorage(WavFiles.Floats(48000, 2, new float[9600])), "two");
        _player.Tracks.Add(one);
        _player.Tracks.Add(two);
        _player.CurrentTrack = one;
        var told = 0;
        _player.PropertyChanged += (_, e) => told += e.PropertyName == nameof(AudioPlayer.Info) ? 1 : 0;

        _player.CurrentTrack = two;

        Assert.That(told, Is.EqualTo(1));
    }

    [Test]
    public void APositionSet_IsWhereItPlays()
    {
        Add(("one", 3));
        _player.PlayOrPause();

        _player.Position = TimeSpan.FromSeconds(2);

        Assert.That(_playback.Position, Is.EqualTo(TimeSpan.FromSeconds(2)));
        Assert.That(_player.Remaining, Is.EqualTo(TimeSpan.FromSeconds(1)));
    }

    [Test]
    public void TheVolume_IsHalfToBeginWith_AndThePlaybacks()
    {
        Assert.That(_player.Volume, Is.EqualTo(0.5f));
        Assert.That(_playback.Volume, Is.EqualTo(0.5f));

        _player.Volume = 0.3f;
        Assert.That(_playback.Volume, Is.EqualTo(0.3f));
        _player.Volume = 7;
        Assert.That(_player.Volume, Is.EqualTo(1f));
        Assert.That(_playback.Volume, Is.EqualTo(1f));
    }

    // Said, and passed by when the one before it ends.
    [Test]
    public void ATrackThatCanNotBePlayed_IsSaid_AndPassedBy()
    {
        var tracks = Add(("one", 0.2));
        var broken = new AudioTrack(new SoundMemoryStorage([1, 2, 3, 4, 5, 6, 7, 8]), "broken");
        var three = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(0.2, "three")), "three");
        _player.Tracks.Add(broken);
        _player.Tracks.Add(three);

        _player.CurrentTrack = broken;
        Assert.That(_player.HasFailed, Is.True);
        Assert.That(_player.FailedTrack, Is.SameAs(broken));
        Assert.That(_player.CannotRead(broken), Is.True);
        Assert.That(_player.FailedTrackTitle, Is.EqualTo("broken"));

        _player.CurrentTrack = tracks[0];
        Assert.That(_player.HasFailed, Is.False);
        _player.PlayOrPause();
        RenderUntil(() => _player.CurrentTrack == three && _player.IsPlaying);
    }

    [Test]
    public void WhatCanBeDone_IsSaid()
    {
        Assert.That(_player.PlayOrPauseCommand.CanExecute(), Is.False);
        Assert.That(_player.StopCommand.CanExecute(), Is.False);
        Assert.That(_player.PlayNextCommand.CanExecute(), Is.False);
        var told = 0;
        _player.PlayNextCommand.CanExecuteChanged += (_, _) => told++;

        Add(("one", 1), ("two", 1));
        Assert.That(told, Is.GreaterThan(0), "the list changed what can be done");
        Assert.That(_player.PlayOrPauseCommand.CanExecute(), Is.True);
        Assert.That(_player.PlayNextCommand.CanExecute(), Is.True);
        Assert.That(_player.PlayPreviousCommand.CanExecute(), Is.False);
        _player.PlayOrPause();
        _context.Run();
        Assert.That(_player.StopCommand.CanExecute(), Is.True);
        Assert.That(_player.PlayPreviousCommand.CanExecute(), Is.True);
        Assert.That(_player.ChangeRepeatCommand.CanExecute(), Is.True);
    }

    // The end of the one that played, told after the next was chosen, is not the next's end.
    [Test]
    public void AnEndToldLate_DoesNotPassTheChosenOneBy()
    {
        var tracks = Add(("one", 0.2), ("two", 3), ("three", 3));
        _player.PlayOrPause();
        var block = new float[2 * 480];
        Assert.That(SpinWait.SpinUntil(() =>
        {
            _engine.Render(block, AudioFormat.Default);
            return _engine.Voices == 0;
        }, Patience), Is.True);

        _player.PlayNext();
        _context.Run();

        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
    }

    [Test]
    public void RepeatingAListOfOne_PlaysItAgain()
    {
        Add(("one", 0.2));
        _player.Repeat = AudioRepeat.List;
        var ended = 0;
        _playback.Ended += (_, _) => ended++;
        _player.PlayOrPause();

        RenderUntil(() => ended == 2);

        Assert.That(_player.IsPlaying, Is.True);
    }

    // Taken away after it was listed: passed by on the way to the next.
    [Test]
    public void ATrackThatFailsToOpenOnTheWay_IsPassedBy()
    {
        var storage = new FailingStorage(WavFiles.Tone(0.2, "two"));
        Add(("one", 0.2));
        var two = new AudioTrack(storage, "two");
        var three = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(0.2, "three")), "three");
        _player.Tracks.Add(two);
        _player.Tracks.Add(three);
        RunUntil(() => _player.InfoOf(two) != null);
        storage.Fails = true;

        _player.PlayOrPause();

        RenderUntil(() => _player.CurrentTrack == three && _player.IsPlaying);
        Assert.That(_player.CannotRead(two), Is.True);
    }

    // The engine's voices taken: a seek says it could not, and the track is not called broken.
    [Test]
    public void ASeekWithNoVoiceToSpare_IsSaid()
    {
        using var engine = new AudioEngine(new AudioEngineSettings { Voices = 1 });
        using var playback = new AudioPlayback(engine);
        using var player = new AudioPlayer(playback);
        var track = new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(2, "one")), "one");
        player.Tracks.Add(track);
        player.PlayOrPause();

        Assert.DoesNotThrow(() => player.Position = TimeSpan.FromSeconds(1));
        Assert.That(player.HasFailed, Is.True);
        Assert.That(player.CannotRead(track), Is.False);
    }

    // A track that could not play - no voice to spare - and then plays is said to have failed no more.
    [Test]
    public void AFailedTrackThatThenPlays_IsSaidNoMore()
    {
        using var engine = new AudioEngine(new AudioEngineSettings { Voices = 1 });
        using var playback = new AudioPlayback(engine);
        using var player = new AudioPlayer(playback);
        player.Tracks.Add(new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(2, "one")), "one"));
        player.PlayOrPause();
        player.Position = TimeSpan.FromSeconds(1);
        Assert.That(player.HasFailed, Is.True);

        var block = new float[2 * 480];
        Assert.That(SpinWait.SpinUntil(() =>
        {
            engine.Render(block, AudioFormat.Default);
            return engine.Voices == 0;
        }, Patience), Is.True);
        player.PlayOrPause();

        Assert.That(player.IsPlaying, Is.True);
        Assert.That(player.HasFailed, Is.False);
    }

    // Next on a list of one changes nothing, and leaves nothing to play the one chosen later.
    [Test]
    public void ANextThatChangedNothing_DoesNotPlayALaterChoice()
    {
        Add(("one", 3));
        _player.PlayOrPause();
        _player.PlayNext();
        _player.PlayOrPause();
        var two = Add(("two", 3))[0];

        _player.CurrentTrack = two;

        Assert.That(_playback.State, Is.Not.EqualTo(AudioPlaybackState.Playing));
    }

    // Closed - a tab closed -, the music ends; the list, the choice and the settings stay, and play again.
    [Test]
    public void AClosedPlayer_KeepsItsList_AndPlaysAgain()
    {
        var tracks = Add(("one", 1), ("two", 1));
        _player.Repeat = AudioRepeat.List;
        _player.CurrentTrack = tracks[1];
        _player.PlayOrPause();

        _player.Close();
        _context.Run();

        Assert.That(_player.State, Is.EqualTo(AudioPlaybackState.Stopped));
        Assert.That(_player.Info, Is.Null);
        Assert.That(_playback.Info, Is.Null);
        Assert.That(_player.Tracks, Is.EqualTo(tracks));
        Assert.That(_player.CurrentTrack, Is.SameAs(tracks[1]));
        Assert.That(_player.Repeat, Is.EqualTo(AudioRepeat.List));
        _player.PlayOrPause();
        _context.Run();
        Assert.That(_player.IsPlaying, Is.True);
        Assert.That(_player.Info.Tags.Title, Is.EqualTo("two"));
    }

    // A list of its own given: the old one is no longer listened to.
    [Test]
    public void AListGiven_IsTheOneListenedTo()
    {
        var old = _player.Tracks;
        var tracks = Add(("one", 1));
        _player.Tracks = [tracks[0]];

        old.Add(new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(1, "gone")), "gone"));

        Assert.That(_player.TrackCount, Is.EqualTo(1));
        _player.Tracks.Add(new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(1, "two")), "two"));
        Assert.That(_player.TrackCount, Is.EqualTo(2));
    }

    private AudioTrack[] Add(params (string Title, double Seconds)[] sounds)
    {
        var tracks = sounds
            .Select(sound => new AudioTrack(new SoundMemoryStorage(WavFiles.Tone(sound.Seconds, sound.Title)), sound.Title))
            .ToArray();
        foreach (var track in tracks)
        {
            _player.Tracks.Add(track);
        }

        return tracks;
    }

    private List<AudioTrack> PlayNextFour()
    {
        var played = new List<AudioTrack>();
        for (var step = 0; step < 4; step++)
        {
            _player.PlayNext();
            played.Add(_player.CurrentTrack);
        }

        return played;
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

    private void RenderUntil(Func<bool> condition)
    {
        var block = new float[2 * 480];
        var waited = SpinWait.SpinUntil(() =>
        {
            _engine.Render(block, AudioFormat.Default);
            _ = _playback.State;
            _context.Run();
            return condition();
        }, Patience);
        Assert.That(waited, Is.True);
    }
}
