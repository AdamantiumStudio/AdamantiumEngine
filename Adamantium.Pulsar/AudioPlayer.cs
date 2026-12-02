using Adamantium.Core.Collections;
using Adamantium.MVVM;

namespace Adamantium.Pulsar;

/// <summary>Plays sound files - WAV, FLAC, MP3, Ogg Vorbis, Opus - and internet radio stations one after another from its
/// <see cref="Tracks"/>, as a player does: play and pause, stop, the previous and the next, repeat and shuffle, the
/// position and the volume. It needs no view: the list goes on to its next track whether anything shows it or not. A
/// view shows its properties and calls its methods. Made on a thread with a <see cref="SynchronizationContext"/>, it says
/// everything there, as its <see cref="AudioPlayback"/> does. Made with none, it reads the files it lists on the thread
/// that lists them, reads no station before it is played, and goes on along the list on the thread its playback says a
/// track ended on: an application with no context keeps the player to one thread itself.</summary>
[ViewModel]
public sealed partial class AudioPlayer : IDisposable
{
    private const int StationsReadAtOnce = 3;
    private static readonly TimeSpan RestartAfter = TimeSpan.FromSeconds(3);

    private readonly SynchronizationContext _context = SynchronizationContext.Current;
    private readonly bool _ownsPlayback;
    private readonly HashSet<AudioTrack> _beingRead = [];
    private readonly Random _random = new();
    private readonly Dictionary<AudioTrack, SoundInfo> _infos = [];
    private readonly HashSet<AudioTrack> _unreadable = [];
    private readonly Dictionary<AudioTrack, int> _numbers = [];
    private readonly Dictionary<AudioTrack, int> _listed = [];
    private readonly CancellationTokenSource _stationReading = new();
    private readonly SemaphoreSlim _stationReads = new(StationsReadAtOnce);
    private Task _infoReading = Task.CompletedTask;
    private List<AudioTrack> _shuffled = [];
    private AudioPlayback _playback;
    private TrackingCollection<AudioTrack> _tracks;
    private AudioTrack _currentTrack;
    private float _volume = 0.5f;
    private SoundInfo _info;
    private AudioTrack _passedOnTo;
    private int _currentAt = -1;
    private int _chosenAt = -1;
    private bool _isCurrentTakenOff;
    private AudioTrack _played;
    private AudioTrack _open;
    private AudioPlaybackProblem _toldProblem;
    private bool _playsChosen;
    private volatile bool _isDisposed;

    /// <summary>To the default device of the system, through a playback of its own: made at once, so the first play is
    /// heard at once, and let go by <see cref="Close"/> and <see cref="Dispose"/>. Where the system has no device output,
    /// a track played fails.</summary>
    public AudioPlayer()
    {
        _ownsPlayback = true;
        MakePlayback();
        Tracks = [];
    }

    /// <summary>Through <paramref name="playback"/> - of the application's own engine, say -, which it does not dispose.
    /// </summary>
    public AudioPlayer(AudioPlayback playback)
    {
        ArgumentNullException.ThrowIfNull(playback);
        Listen(playback);
        Tracks = [];
    }

    /// <summary>What is known of a track changed: it was read, found unreadable, or numbered anew. Null of every track,
    /// as the list changed.</summary>
    public event EventHandler<AudioTrack> TrackInfoChanged;

    /// <summary>The list, played in its order unless <see cref="IsShuffled"/>; what each is is read once listed.</summary>
    public TrackingCollection<AudioTrack> Tracks
    {
        get => _tracks;
        set => UseTracks(value);
    }

    /// <summary>What plays, or will once played; choosing another plays it, if one was playing. Null chosen for the track
    /// just taken off the list - as a list view does when its row goes - is not taken: that track plays on.</summary>
    public AudioTrack CurrentTrack
    {
        get => _currentTrack;
        set => MakeCurrent(value);
    }

    /// <summary>What it plays through; null where the system has no device output, and after <see cref="Close"/> until a
    /// track is opened again.</summary>
    public AudioPlayback Playback => _playback;

    [Bindable]
    public partial AudioPlaybackState State { get; private set; }

    [Bindable]
    public partial bool IsPlaying { get; private set; }

    /// <summary>Where in the track it is, as the playback says it now; set, it goes there. Raised as it is changed, not
    /// as it plays on: a view reads it as often as it draws.</summary>
    public TimeSpan Position
    {
        get => _playback?.Position ?? TimeSpan.Zero;
        set => SeekTo(value);
    }

    [Bindable]
    public partial TimeSpan Duration { get; private set; }

    /// <summary>What is left of the track, as <see cref="Position"/> says it.</summary>
    public TimeSpan Remaining => GetRemaining();

    /// <summary>Of a station, what came and was not played yet: what plays on through a drop. Read as
    /// <see cref="Position"/> is.</summary>
    public TimeSpan Buffered => _playback?.Buffered ?? TimeSpan.Zero;

    /// <summary>0 is silence, 1 as it is; half to begin with. Kept within those.</summary>
    public float Volume
    {
        get => _volume;
        set => SetVolume(value);
    }

    [Bindable]
    public partial AudioRepeat Repeat { get; set; }

    /// <summary>The list played in an order of chance, each track once.</summary>
    [Bindable]
    public partial bool IsShuffled { get; set; }

    /// <summary>How many tracks the list has.</summary>
    [Bindable]
    public partial int TrackCount { get; private set; }

    /// <summary>How many of the list are stations.</summary>
    [Bindable]
    public partial int StationCount { get; private set; }

    /// <summary>Of all the tracks whose length is read so far.</summary>
    [Bindable]
    public partial TimeSpan TotalDuration { get; private set; }

    /// <summary>Of the track open; null while none is. Raised as each track opens, though it says the same as the last.
    /// </summary>
    public SoundInfo Info
    {
        get => _info;
        private set => SetInfo(value);
    }

    /// <summary>The track that could not be played, while <see cref="HasFailed"/>.</summary>
    [Bindable]
    public partial AudioTrack FailedTrack { get; private set; }

    /// <summary>The current track's title, of its tags once read; its name until then. Null while there is none.</summary>
    [Bindable]
    public partial string TrackTitle { get; private set; }

    /// <summary>The title of <see cref="FailedTrack"/>, as <see cref="TrackTitle"/> is the current one's.</summary>
    [Bindable]
    public partial string FailedTrackTitle { get; private set; }

    /// <summary>A track could not be played: said until this is cleared, as closing what says it does.</summary>
    [Bindable]
    public partial bool HasFailed { get; set; }

    /// <summary>Why <see cref="FailedTrack"/>, a station, did not play, or stopped by itself; none of a file.</summary>
    [Bindable]
    public partial AudioPlaybackProblem Problem { get; private set; }

    /// <summary>The current track is a station: of no length and no position, it is listened to as it comes.</summary>
    [Bindable]
    public partial bool IsLive { get; private set; }

    /// <summary>What the station says plays now; null of a file, and until the station says.</summary>
    [Bindable]
    public partial string StreamTitle { get; private set; }

    /// <summary>The station dropped, and is connected to again while what came plays on.</summary>
    [Bindable]
    public partial bool IsReconnecting { get; private set; }

    /// <summary>The try of connecting again it is at, from 1 to <see cref="ReconnectAttempts"/>; 0 while connected.
    /// </summary>
    [Bindable]
    public partial int ReconnectAttempt { get; private set; }

    /// <summary>How many times a station that dropped is connected to again before it is given up.</summary>
    [Bindable]
    public partial int ReconnectAttempts { get; private set; }

    /// <summary>Plays, or pauses what plays; with nothing chosen, the first of the list. A station connecting is stopped:
    /// the wait is ended. Played so, a station the list went on to is the one chosen: one that does not answer is said,
    /// not passed by. Its command needs a track chosen, or a list.</summary>
    [Command(CanExecute = nameof(CanPlayOrPause))]
    public void PlayOrPause()
    {
        _passedOnTo = null;
        if (_currentTrack == null)
        {
            ChooseAt(GetOrder().Count > 0 ? 0 : -1, plays: true);
            return;
        }

        if (_playback is { State: AudioPlaybackState.Connecting })
        {
            Stop();
            return;
        }

        if (IsPlaybackPlaying())
        {
            _playback.Pause();
        }
        else if (IsCurrentOpen() || Open(_currentTrack))
        {
            TryPlay();
        }

        TellState();
    }

    /// <summary>Makes <paramref name="track"/> the current one and plays it from its beginning, as a double click on a
    /// row does; one that can not be read is passed by.</summary>
    public void Play(AudioTrack track)
    {
        if (track != null && !CannotRead(track))
            Choose(track, plays: true);
    }

    /// <summary>A station stopped says no song: the one it said is over by the time it plays again.</summary>
    [Command(CanExecute = nameof(CanStop))]
    public void Stop()
    {
        _passedOnTo = null;
        _playback?.Stop();
        if (IsLive)
            StreamTitle = null;

        TellState();
    }

    /// <summary>The previous track; within the first seconds of one, the same from its beginning. A station has no
    /// beginning to go back to: the previous is played however long it was listened to, and with none before it, its
    /// command can not.</summary>
    [Command(CanExecute = nameof(CanPlayPrevious))]
    public void PlayPrevious()
    {
        var before = IndexBeforeCurrent();
        if (before < 0 || Position > RestartAfter && !IsLive)
        {
            SeekTo(TimeSpan.Zero);
            return;
        }

        ChooseAt(before, IsPlaybackPlaying());
    }

    /// <summary>The next track; after the last, the first.</summary>
    [Command(CanExecute = nameof(CanPlayNext))]
    public void PlayNext() => ChooseAt(IndexAfterCurrent(wraps: true), IsPlaybackPlaying());

    /// <summary>Repeat goes on: off, then the list, then the track, then off again. Repeat is not of a station: its
    /// command can not while one is current.</summary>
    [Command(CanExecute = nameof(CanChangeRepeat))]
    public void ChangeRepeat() => Repeat = Repeat switch
    {
        AudioRepeat.Off => AudioRepeat.List,
        AudioRepeat.List => AudioRepeat.Track,
        _ => AudioRepeat.Off,
    };

    /// <summary>Stops, closes the track and lets its own playback - and the device - go; the list, the current track and
    /// the settings stay, and a track opened again is played through a playback made anew. A playback given only closes
    /// its sound.</summary>
    public void Close()
    {
        _played = null;
        _open = null;
        _passedOnTo = null;
        if (_ownsPlayback && _playback is { } own)
        {
            StopListening(own);
            own.Dispose();
            RaisePropertyChanged(nameof(Playback));
        }
        else
        {
            _playback?.Close();
        }

        Info = null;
        StreamTitle = null;
        TellState();
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        Close();
        _isDisposed = true;
        if (_playback != null)
            StopListening(_playback);

        if (_tracks != null)
            _tracks.CollectionChanged -= OnTracksChanged;

        _stationReading.Cancel();
    }

    private void MakeCurrent(AudioTrack track)
    {
        var old = _currentTrack;
        if (track == old)
            return;

        if (track == null && old != null && WasJustTakenOff(old))
        {
            RaisePropertyChanged(nameof(CurrentTrack));
            return;
        }

        _currentTrack = track;
        RaisePropertyChanged(nameof(CurrentTrack));
        if (old != null && IsForgotten(old))
        {
            _infos.Remove(old);
            _unreadable.Remove(old);
        }

        TellTitles();
        IsLive = track is { IsLive: true };
        _passedOnTo = null;
        _currentAt = _chosenAt >= 0 ? _chosenAt : IndexOf(GetOrder(), track);
        _isCurrentTakenOff = false;
        var plays = _playsChosen || IsPlaybackPlaying();
        _playsChosen = false;
        if (Open(track) && plays)
            TryPlay();

        TellState();
    }

    private bool ChooseAt(int at, bool plays) => Choose(at >= 0 ? GetOrder()[at] : null, plays, at);

    private bool Choose(AudioTrack track, bool plays, int at = -1)
    {
        if (track == _currentTrack)
        {
            if (at >= 0)
            {
                _currentAt = at;
                _isCurrentTakenOff = false;
            }

            if (track != null && plays && (IsCurrentOpen() || Open(track)))
            {
                SeekTo(TimeSpan.Zero);
                TryPlay();
                TellState();
            }

            return IsCurrentOpen();
        }

        _playsChosen = plays;
        _chosenAt = at;
        try
        {
            CurrentTrack = track;
        }
        finally
        {
            _playsChosen = false;
            _chosenAt = -1;
        }

        return IsCurrentOpen();
    }

    private bool Open(AudioTrack track)
    {
        _played = null;
        _open = null;
        _toldProblem = AudioPlaybackProblem.None;
        StreamTitle = null;
        var playback = track == null ? _playback : PlaybackToUse();
        if (track == null || playback == null)
        {
            playback?.Close();
            Info = null;
            TellState();
            if (track != null)
                Fail(track, isBroken: false);

            return false;
        }

        if (track.IsLive)
        {
            playback.Open(track.Address);
            _open = track;
            Info = null;
            HasFailed = false;
            TellState();
            return true;
        }

        try
        {
            playback.Open(track.Storage);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Info = null;
            TellState();
            Fail(track, isBroken: true);
            return false;
        }

        _open = track;
        Know(track, playback.Info);
        Info = playback.Info;
        HasFailed = false;
        TellState();
        return true;
    }

    private void TryPlay()
    {
        try
        {
            _toldProblem = AudioPlaybackProblem.None;
            if (_currentTrack != null && _currentTrack == FailedTrack)
                HasFailed = false;

            _playback.Play();
            _played = _currentTrack;
        }
        catch (InvalidOperationException)
        {
            Fail(_currentTrack, isBroken: false);
        }
    }

    private void SeekTo(TimeSpan position)
    {
        try
        {
            _playback?.Seek(position);
        }
        catch (InvalidOperationException)
        {
            Fail(_currentTrack, isBroken: false);
        }

        TellState();
    }

    private void Fail(AudioTrack track, bool isBroken, AudioPlaybackProblem problem = AudioPlaybackProblem.None)
    {
        if (track == null)
            return;

        if (isBroken)
            KnowUnreadable(track);

        FailedTrack = track;
        Problem = problem;
        TellTitles();
        HasFailed = true;
    }

    private void OnPlaybackStateChanged(object sender, EventArgs e)
    {
        TellStation();
        TellState();
    }

    private void OnStreamTitleChanged(object sender, EventArgs e) => StreamTitle = _playback?.StreamTitle;

    private void TellStation()
    {
        if (_open is not { IsLive: true } station || _playback is not { } playback)
            return;

        var problem = playback.Problem;
        if (playback.Info is { } info && problem == AudioPlaybackProblem.None)
        {
            Info = info;
            Know(station, info);
        }

        if (problem == _toldProblem)
            return;

        _toldProblem = problem;
        if (problem == AudioPlaybackProblem.None || station != _currentTrack)
            return;

        var isBroken = problem is AudioPlaybackProblem.Unreachable or AudioPlaybackProblem.Aac
            or AudioPlaybackProblem.Playlist or AudioPlaybackProblem.NotSound;
        var wasPassedOnTo = station == _passedOnTo;
        StreamTitle = null;
        Fail(station, isBroken, problem);
        if (isBroken && wasPassedOnTo)
            PlayAfter(station);
    }

    private void OnPlaybackEnded(object sender, EventArgs e)
    {
        var ended = _played;
        _played = null;
        if (sender != _playback || ended == null || ended != _currentTrack)
            return;

        if (Repeat == AudioRepeat.Track)
        {
            TryPlay();
            return;
        }

        PlayAfter(ended);
    }

    private void PlayAfter(AudioTrack ended)
    {
        var wraps = Repeat == AudioRepeat.List;
        var order = GetOrder();
        var wasTakenOff = _isCurrentTakenOff;
        var endedAt = wasTakenOff ? -1 : _currentAt;
        var at = IndexAfterCurrent(wraps);
        for (var tried = 0; tried < order.Count && at >= 0 && at != endedAt; tried++)
        {
            var track = order[at];
            if (!CannotRead(track) && Choose(track, plays: true, at))
            {
                _passedOnTo = track.IsLive ? track : null;
                return;
            }

            at = at + 1 < order.Count ? at + 1 : wraps ? 0 : -1;
        }

        if (wraps && !CannotRead(ended) && !wasTakenOff && (at >= 0 && at == endedAt || order.Count == 0))
        {
            Choose(ended, plays: true, endedAt);
            return;
        }

        TellState();
    }

    private bool IsPlaybackPlaying() =>
        _playback is { State: AudioPlaybackState.Playing or AudioPlaybackState.Connecting };

    private bool IsCurrentOpen() => _open != null && _open == _currentTrack;

    private TimeSpan GetRemaining()
    {
        var position = Position;
        return Duration > position ? Duration - position : TimeSpan.Zero;
    }

    private void SetVolume(float volume)
    {
        var kept = Math.Clamp(float.IsFinite(volume) ? volume : 1, 0, 1);
        SetProperty(ref _volume, kept, nameof(Volume));
        if (_playback != null)
            _playback.Volume = kept;
    }

    partial void OnIsShuffledChanged(bool value)
    {
        Shuffle();
        TellCommands();
    }

    private void SetInfo(SoundInfo info)
    {
        if (ReferenceEquals(info, _info))
            return;

        _info = info;
        RaisePropertyChanged(nameof(Info));
    }

    private AudioPlayback PlaybackToUse() => _playback ?? (_ownsPlayback && !_isDisposed ? MakePlayback() : null);

    private AudioPlayback MakePlayback()
    {
        try
        {
            Listen(new AudioPlayback());
        }
        catch (PlatformNotSupportedException)
        {
        }

        return _playback;
    }

    private void Listen(AudioPlayback playback)
    {
        _playback = playback;
        playback.StateChanged += OnPlaybackStateChanged;
        playback.Ended += OnPlaybackEnded;
        playback.StreamTitleChanged += OnStreamTitleChanged;
        playback.Volume = _volume;
        RaisePropertyChanged(nameof(Playback));
    }

    private void StopListening(AudioPlayback playback)
    {
        playback.StateChanged -= OnPlaybackStateChanged;
        playback.Ended -= OnPlaybackEnded;
        playback.StreamTitleChanged -= OnStreamTitleChanged;
        if (_ownsPlayback)
            _playback = null;
    }

    private void TellTitles()
    {
        TrackTitle = TitleOf(_currentTrack);
        FailedTrackTitle = TitleOf(FailedTrack);
    }

    private void TellState()
    {
        var state = _playback?.State ?? AudioPlaybackState.Stopped;
        State = state;
        IsPlaying = state == AudioPlaybackState.Playing;
        Duration = _playback?.Duration ?? TimeSpan.Zero;
        ReconnectAttempt = _playback?.ReconnectAttempt ?? 0;
        ReconnectAttempts = _playback?.ReconnectAttempts ?? 0;
        IsReconnecting = ReconnectAttempt > 0;
        RaisePropertyChanged(nameof(Position));
        RaisePropertyChanged(nameof(Remaining));
        RaisePropertyChanged(nameof(Buffered));
        TellCommands();
    }

    private void TellCommands()
    {
        PlayOrPauseCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        PlayPreviousCommand.RaiseCanExecuteChanged();
        PlayNextCommand.RaiseCanExecuteChanged();
        ChangeRepeatCommand.RaiseCanExecuteChanged();
    }

    private bool CanPlayOrPause() => _currentTrack != null || _tracks is { Count: > 0 };

    private bool CanStop() => State != AudioPlaybackState.Stopped;

    private bool CanPlayPrevious() => _currentTrack != null && (!IsLive || IndexBeforeCurrent() >= 0);

    private bool CanPlayNext() => IndexAfterCurrent(wraps: true) >= 0;

    private bool CanChangeRepeat() => !IsLive;
}
