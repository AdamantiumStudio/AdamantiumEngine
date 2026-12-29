using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;
using Adamantium.IOS.AVFAudio;

namespace Adamantium.Pulsar.Playback;

/// <summary>What iOS says of the application's sound: a call or another application takes it over and gives it back,
/// the headphones are pulled out. Raised on the thread of the context it was made with.</summary>
internal sealed unsafe class SoundInterruptions : IDisposable
{
    private const string Interrupted = "interrupted:";
    private const string RouteChanged = "routeChanged:";
    private const string Deallocate = "dealloc";

    private static readonly IntPtr Class = new ObjCClassBuilder("AdamantiumSoundInterruptions", "NSObject")
        .AddMethod(Interrupted, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnInterrupted, "v@:@")
        .AddMethod(RouteChanged, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnRouteChanged, "v@:@")
        .AddMethod(Deallocate, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, void>)&OnDeallocate, "v@:")
        .Register();

    private readonly SynchronizationContext _context;
    private readonly IntPtr _observer;
    private volatile bool _isDisposed;

    public SoundInterruptions(SynchronizationContext context)
    {
        _context = context;
        _observer = NSObject.New(Class);
        ObjCManagedObject.Attach(_observer, this);
        NSNotificationCenter.AddObserver(_observer, Interrupted, AVAudioSession.InterruptionNotification);
        NSNotificationCenter.AddObserver(_observer, RouteChanged, AVAudioSession.RouteChangeNotification);
    }

    /// <summary>The sound was taken over: nothing of the application's is heard.</summary>
    public event Action Began;

    /// <summary>The sound was given back; whether what played may play on.</summary>
    public event Action<bool> Ended;

    /// <summary>The device played to went; the sound would go on from the loudspeaker.</summary>
    public event Action DeviceLost;

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        NSNotificationCenter.RemoveObserver(_observer);
        NSObject.Release(_observer);
    }

    private void Tell(Action change)
    {
        if (_context == null)
        {
            TellNow(change);
        }
        else
        {
            _context.Post(state => TellNow((Action)state), change);
        }
    }

    private void TellNow(Action change)
    {
        if (!_isDisposed)
        {
            change();
        }
    }

    private void RaiseBegan() => Began?.Invoke();

    private void RaiseDeviceLost() => DeviceLost?.Invoke();

    [UnmanagedCallersOnly]
    private static void OnInterrupted(IntPtr self, IntPtr selector, IntPtr notification)
    {
        if (ObjCManagedObject.Get<SoundInterruptions>(self) is not { } interruptions)
        {
            return;
        }

        if (AVAudioSession.BeginsInterruption(notification))
        {
            interruptions.Tell(interruptions.RaiseBegan);
        }
        else
        {
            var letsResume = AVAudioSession.LetsResume(notification);
            interruptions.Tell(() => interruptions.Ended?.Invoke(letsResume));
        }
    }

    // Not as it is disposed: the center holds the observer while it tells it something, on another thread too.
    [UnmanagedCallersOnly]
    private static void OnDeallocate(IntPtr self, IntPtr selector)
    {
        ObjCManagedObject.Release(self);
        NSObject.PassOnDeallocate(self, selector);
    }

    // On a thread of the system's.
    [UnmanagedCallersOnly]
    private static void OnRouteChanged(IntPtr self, IntPtr selector, IntPtr notification)
    {
        if (AVAudioSession.HasLostDevice(notification) &&
            ObjCManagedObject.Get<SoundInterruptions>(self) is { } interruptions)
        {
            interruptions.Tell(interruptions.RaiseDeviceLost);
        }
    }
}
