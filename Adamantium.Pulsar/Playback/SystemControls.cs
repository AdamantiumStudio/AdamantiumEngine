using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.MediaPlayer;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Pulsar.Playback;

/// <summary>The Control Center and the lock screen of iOS: they show what plays, and say what the user presses there,
/// or on the headphones, on the thread of the context this was made with.</summary>
internal sealed unsafe class SystemControls : IDisposable
{
    private const string Play = "play:";
    private const string Pause = "pause:";
    private const string PlayOrPause = "playOrPause:";
    private const string PlayNext = "playNext:";
    private const string PlayPrevious = "playPrevious:";
    private const string Seek = "seek:";

    // Each takes the command's event and says whether it was done.
    private const string Signature = "q@:@";

    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumSystemControls", "NSObject")
        .AddMethod(Play, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint>)&OnPlay, Signature)
        .AddMethod(Pause, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint>)&OnPause, Signature)
        .AddMethod(PlayOrPause, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint>)&OnPlayOrPause, Signature)
        .AddMethod(PlayNext, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint>)&OnPlayNext, Signature)
        .AddMethod(PlayPrevious, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint>)&OnPlayPrevious, Signature)
        .AddMethod(Seek, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint>)&OnSeek, Signature)
        .Register();

    private readonly SynchronizationContext _context;
    private readonly IntPtr _target;
    private bool _isDisposed;

    public SystemControls(SynchronizationContext context)
    {
        _context = context;
        _target = NSObject.New(Class);
        ObjCManagedObject.Attach(_target, this);
        MPRemoteCommand.AddTarget(MPRemoteCommandCenter.Play, _target, Play);
        MPRemoteCommand.AddTarget(MPRemoteCommandCenter.Pause, _target, Pause);
        MPRemoteCommand.AddTarget(MPRemoteCommandCenter.TogglePlayPause, _target, PlayOrPause);
        MPRemoteCommand.AddTarget(MPRemoteCommandCenter.NextTrack, _target, PlayNext);
        MPRemoteCommand.AddTarget(MPRemoteCommandCenter.PreviousTrack, _target, PlayPrevious);
        MPRemoteCommand.AddTarget(MPRemoteCommandCenter.ChangePosition, _target, Seek);
    }

    public event Action PlayRequested;

    public event Action PauseRequested;

    /// <summary>As the one button of headphones says it.</summary>
    public event Action PlayOrPauseRequested;

    public event Action NextRequested;

    public event Action PreviousRequested;

    /// <summary>To where in the track.</summary>
    public event Action<TimeSpan> SeekRequested;

    /// <summary>Has the system show <paramref name="playing"/> from now on; null for nothing.</summary>
    public void Show(NowPlaying playing)
    {
        // The application's loop is one call of UIKit's, whose pool is not emptied while it runs.
        var pool = ObjCRuntime.PushAutoreleasePool();
        try
        {
            MPRemoteCommand.SetEnabled(MPRemoteCommandCenter.NextTrack, playing is { CanPlayNext: true });
            MPRemoteCommand.SetEnabled(MPRemoteCommandCenter.PreviousTrack, playing is { CanPlayPrevious: true });
            MPRemoteCommand.SetEnabled(MPRemoteCommandCenter.ChangePosition,
                playing is { IsLive: false } && playing.Duration > TimeSpan.Zero);
            MPNowPlayingInfoCenter.SetInfo(playing == null ? IntPtr.Zero : ToDictionary(playing));
        }
        finally
        {
            ObjCRuntime.PopAutoreleasePool(pool);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        MPRemoteCommand.RemoveTarget(MPRemoteCommandCenter.Play, _target);
        MPRemoteCommand.RemoveTarget(MPRemoteCommandCenter.Pause, _target);
        MPRemoteCommand.RemoveTarget(MPRemoteCommandCenter.TogglePlayPause, _target);
        MPRemoteCommand.RemoveTarget(MPRemoteCommandCenter.NextTrack, _target);
        MPRemoteCommand.RemoveTarget(MPRemoteCommandCenter.PreviousTrack, _target);
        MPRemoteCommand.RemoveTarget(MPRemoteCommandCenter.ChangePosition, _target);
        Show(null);
        ObjCManagedObject.Release(_target);
        NSObject.Release(_target);
    }

    private static IntPtr ToDictionary(NowPlaying playing)
    {
        var keys = new List<string>();
        var values = new List<IntPtr>();
        AddText(MPNowPlayingInfoCenter.Title, playing.Title);
        AddText(MPNowPlayingInfoCenter.Artist, playing.Artist);
        AddText(MPNowPlayingInfoCenter.AlbumTitle, playing.Album);
        Add(MPNowPlayingInfoCenter.Rate, NSNumber.Create(playing.Rate));
        if (playing.IsLive)
        {
            Add(MPNowPlayingInfoCenter.IsLiveStream, NSNumber.Create((nint)1));
        }
        else
        {
            Add(MPNowPlayingInfoCenter.Duration, NSNumber.Create(playing.Duration.TotalSeconds));
            Add(MPNowPlayingInfoCenter.ElapsedTime, NSNumber.Create(playing.Position.TotalSeconds));
        }

        return NSDictionary.Create(CollectionsMarshal.AsSpan(keys), CollectionsMarshal.AsSpan(values));

        void AddText(string key, string text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                Add(key, NSObject.Autorelease(NSString.Create(text)));
            }
        }

        void Add(string key, IntPtr value)
        {
            keys.Add(key);
            values.Add(value);
        }
    }

    // The system waits for the answer: what was asked is done after it.
    private static nint Request(IntPtr target, Action<SystemControls> request)
    {
        if (ObjCManagedObject.Get<SystemControls>(target) is { } controls)
        {
            controls.Tell(request);
        }

        return MPRemoteCommand.Success;
    }

    private void Tell(Action<SystemControls> request)
    {
        if (_context == null)
        {
            TellNow(request);
        }
        else
        {
            _context.Post(state => TellNow((Action<SystemControls>)state), request);
        }
    }

    private void TellNow(Action<SystemControls> request)
    {
        if (!_isDisposed)
        {
            request(this);
        }
    }

    [UnmanagedCallersOnly]
    private static nint OnPlay(IntPtr self, IntPtr selector, IntPtr commandEvent) =>
        Request(self, controls => controls.PlayRequested?.Invoke());

    [UnmanagedCallersOnly]
    private static nint OnPause(IntPtr self, IntPtr selector, IntPtr commandEvent) =>
        Request(self, controls => controls.PauseRequested?.Invoke());

    [UnmanagedCallersOnly]
    private static nint OnPlayOrPause(IntPtr self, IntPtr selector, IntPtr commandEvent) =>
        Request(self, controls => controls.PlayOrPauseRequested?.Invoke());

    [UnmanagedCallersOnly]
    private static nint OnPlayNext(IntPtr self, IntPtr selector, IntPtr commandEvent) =>
        Request(self, controls => controls.NextRequested?.Invoke());

    [UnmanagedCallersOnly]
    private static nint OnPlayPrevious(IntPtr self, IntPtr selector, IntPtr commandEvent) =>
        Request(self, controls => controls.PreviousRequested?.Invoke());

    [UnmanagedCallersOnly]
    private static nint OnSeek(IntPtr self, IntPtr selector, IntPtr commandEvent)
    {
        var position = TimeSpan.FromSeconds(MPRemoteCommand.PositionOf(commandEvent));
        return Request(self, controls => controls.SeekRequested?.Invoke(position));
    }
}
