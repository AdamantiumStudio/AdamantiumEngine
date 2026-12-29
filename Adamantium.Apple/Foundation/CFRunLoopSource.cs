using System;
using System.Runtime.InteropServices;

namespace Adamantium.Apple.Foundation;

/// <summary>What wakes the main run loop from any thread, and does its work there. Disposed, it is taken off the loop.
/// </summary>
public sealed unsafe class CFRunLoopSource : IDisposable
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    private readonly Action _perform;
    private GCHandle _self;
    private IntPtr _source;

    /// <summary>Puts on the main loop a source that calls <paramref name="perform"/> there once signaled.</summary>
    public CFRunLoopSource(Action perform)
    {
        _perform = perform ?? throw new ArgumentNullException(nameof(perform));
        _self = GCHandle.Alloc(this);
        var context = new CFRunLoopSourceContext { Info = GCHandle.ToIntPtr(_self), Perform = &Perform };
        _source = CFRunLoopSourceCreate(IntPtr.Zero, 0, &context);
        CFRunLoopAddSource(CFRunLoopGetMain(), _source, CFRunLoop.CommonModes);
    }

    /// <summary>Has the work done as soon as the main loop runs; signaled several times before that, it is done once.
    /// Any thread.</summary>
    public void Signal()
    {
        CFRunLoopSourceSignal(_source);
        CFRunLoopWakeUp(CFRunLoopGetMain());
    }

    /// <summary>Takes the source off the loop: on the main thread, once nothing signals it any more.</summary>
    public void Dispose()
    {
        if (_source == IntPtr.Zero)
        {
            return;
        }

        CFRunLoopSourceInvalidate(_source);
        CFRelease(_source);
        _source = IntPtr.Zero;
        _self.Free();
    }

    [UnmanagedCallersOnly]
    private static void Perform(IntPtr info) => ((CFRunLoopSource)GCHandle.FromIntPtr(info).Target)._perform();

    [DllImport(CoreFoundation)]
    private static extern IntPtr CFRunLoopSourceCreate(IntPtr allocator, nint order, CFRunLoopSourceContext* context);

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopAddSource(IntPtr runLoop, IntPtr source, IntPtr mode);

    [DllImport(CoreFoundation)]
    private static extern IntPtr CFRunLoopGetMain();

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopSourceSignal(IntPtr source);

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopWakeUp(IntPtr runLoop);

    [DllImport(CoreFoundation)]
    private static extern void CFRunLoopSourceInvalidate(IntPtr source);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr value);
}
