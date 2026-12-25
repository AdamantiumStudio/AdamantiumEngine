using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;

namespace Adamantium.MacOS.Foundation;

/// <summary>A timer in the main run loop's modes of AppKit's own loops - the mouse tracked (a window moved, a menu, a
/// drag) and a modal panel - never in the default mode. Disposed, it stops.</summary>
public sealed unsafe class CFRunLoopTimer : IDisposable
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [StructLayout(LayoutKind.Sequential)]
    private struct TimerContext
    {
        public nint Version;
        public IntPtr Info;
        public IntPtr Retain;
        public IntPtr Release;
        public IntPtr CopyDescription;
    }

    [DllImport(CoreFoundation)]
    private static extern IntPtr CFRunLoopTimerCreate(IntPtr allocator, double fireDate, double interval, nuint flags,
        nint order, delegate* unmanaged<IntPtr, IntPtr, void> callout, TimerContext* context);

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopAddTimer(IntPtr runLoop, IntPtr timer, IntPtr mode);

    [DllImport(CoreFoundation)]
    private static extern IntPtr CFRunLoopGetMain();

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopTimerInvalidate(IntPtr timer);

    [DllImport(CoreFoundation)]
    private static extern double CFAbsoluteTimeGetCurrent();

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr value);

    // The values of NSEventTrackingRunLoopMode and NSModalPanelRunLoopMode.
    private static readonly IntPtr EventTrackingMode = NSString.Create("NSEventTrackingRunLoopMode");
    private static readonly IntPtr ModalPanelMode = NSString.Create("NSModalPanelRunLoopMode");

    private readonly Action _tick;
    private GCHandle _self;
    private IntPtr _timer;

    /// <summary>Calls <paramref name="tick"/> every <paramref name="intervalSeconds"/> on the main thread while AppKit
    /// runs a loop of its own there.</summary>
    public CFRunLoopTimer(double intervalSeconds, Action tick)
    {
        _tick = tick ?? throw new ArgumentNullException(nameof(tick));
        _self = GCHandle.Alloc(this);
        var context = new TimerContext { Info = GCHandle.ToIntPtr(_self) };
        _timer = CFRunLoopTimerCreate(IntPtr.Zero, CFAbsoluteTimeGetCurrent() + intervalSeconds, intervalSeconds, 0, 0,
            &Fire, &context);
        CFRunLoopAddTimer(CFRunLoopGetMain(), _timer, EventTrackingMode);
        CFRunLoopAddTimer(CFRunLoopGetMain(), _timer, ModalPanelMode);
    }

    [UnmanagedCallersOnly]
    private static void Fire(IntPtr timer, IntPtr info) => ((CFRunLoopTimer)GCHandle.FromIntPtr(info).Target)._tick();

    public void Dispose()
    {
        if (_timer == IntPtr.Zero)
        {
            return;
        }

        CFRunLoopTimerInvalidate(_timer);
        CFRelease(_timer);
        _timer = IntPtr.Zero;
        _self.Free();
    }
}
