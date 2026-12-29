using Adamantium.MVVM;
using Adamantium.Pulsar.Playback;

namespace Adamantium.Pulsar;

public sealed partial class AudioPlayer
{
    // On iOS, where the system tells of calls and headphones, from a playback listened to until it is not.
    private SoundInterruptions _interruptions;
    // On iOS, while HasSystemControls.
    private SystemControls _systemControls;
    private bool _wasInterrupted;

    /// <summary>The system shows what plays, and has the buttons for it: on iOS in the Control Center, on the lock
    /// screen and on headphones; elsewhere nothing yet. The system has one such place for an application: of several
    /// players, one takes it.</summary>
    [Bindable]
    public partial bool HasSystemControls { get; set; }

    /// <summary>What it tells the system of the current track; null while there is none.</summary>
    internal NowPlaying DescribeNowPlaying()
    {
        if (CurrentTrack == null)
            return null;

        var tags = Info?.Tags;
        return new NowPlaying
        {
            Title = StreamTitle ?? TrackTitle,
            Artist = StreamTitle != null ? TrackTitle : tags?.Artist,
            Album = tags?.Album,
            Duration = Duration,
            Position = IsLive ? TimeSpan.Zero : Position,
            // Asked of the playback: closing, the player tells its own state last.
            Rate = _playback is { State: AudioPlaybackState.Playing } playing ? playing.Speed : 0,
            IsLive = IsLive,
            CanPlayNext = CanPlayNext(),
            CanPlayPrevious = CanPlayPrevious(),
        };
    }

    /// <summary>Plays, unless it does.</summary>
    internal void Resume()
    {
        if (!IsPlaybackPlaying())
            PlayOrPause();
    }

    /// <summary>Pauses what plays; a station still connecting is stopped. What a call paused stays paused.</summary>
    internal void Pause()
    {
        _wasInterrupted = false;
        if (IsPlaybackPlaying())
            PlayOrPause();
    }

    /// <summary>A call or another application took the sound over: what plays is paused.</summary>
    internal void Interrupt()
    {
        if (!IsPlaybackPlaying())
            return;

        PlayOrPause();
        _wasInterrupted = true;
    }

    /// <summary>The sound is the application's again: what was interrupted plays on where the system
    /// <paramref name="letsResume"/>, unless the user did something with the player meanwhile.</summary>
    internal void EndInterruption(bool letsResume)
    {
        var resumes = _wasInterrupted && letsResume;
        _wasInterrupted = false;
        if (resumes)
            Resume();
    }

    partial void OnHasSystemControlsChanged(bool value)
    {
        LetSystemControlsGo();
        if (!value || _isDisposed || !OperatingSystem.IsIOS())
            return;

        _systemControls = new SystemControls(_context);
        _systemControls.PlayRequested += Resume;
        _systemControls.PauseRequested += Pause;
        _systemControls.PlayOrPauseRequested += PlayOrPause;
        _systemControls.NextRequested += PlayNext;
        _systemControls.PreviousRequested += PlayPrevious;
        _systemControls.SeekRequested += SeekTo;
        TellSystem();
    }

    partial void OnTrackTitleChanged(string value) => TellSystem();

    partial void OnStreamTitleChanged(string value) => TellSystem();

    private void LetSystemControlsGo()
    {
        if (_systemControls == null)
            return;

        _systemControls.PlayRequested -= Resume;
        _systemControls.PauseRequested -= Pause;
        _systemControls.PlayOrPauseRequested -= PlayOrPause;
        _systemControls.NextRequested -= PlayNext;
        _systemControls.PreviousRequested -= PlayPrevious;
        _systemControls.SeekRequested -= SeekTo;
        _systemControls.Dispose();
        _systemControls = null;
    }

    private void HearInterruptions()
    {
        if (!OperatingSystem.IsIOS())
            return;

        _interruptions = new SoundInterruptions(_context);
        _interruptions.Began += Interrupt;
        _interruptions.Ended += EndInterruption;
        _interruptions.DeviceLost += Pause;
    }

    private void IgnoreInterruptions()
    {
        if (_interruptions == null)
            return;

        _interruptions.Began -= Interrupt;
        _interruptions.Ended -= EndInterruption;
        _interruptions.DeviceLost -= Pause;
        _interruptions.Dispose();
        _interruptions = null;
    }

    private void TellSystem() => _systemControls?.Show(DescribeNowPlaying());
}
