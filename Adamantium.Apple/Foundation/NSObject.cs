using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>The messages every Objective-C object answers: making, keeping and letting go of it.</summary>
public static unsafe class NSObject
{
    private static readonly IntPtr AllocSelector = ObjCRuntime.RegisterSelector("alloc");
    private static readonly IntPtr InitSelector = ObjCRuntime.RegisterSelector("init");
    private static readonly IntPtr NewSelector = ObjCRuntime.RegisterSelector("new");
    private static readonly IntPtr RetainSelector = ObjCRuntime.RegisterSelector("retain");
    private static readonly IntPtr ReleaseSelector = ObjCRuntime.RegisterSelector("release");
    private static readonly IntPtr AutoreleaseSelector = ObjCRuntime.RegisterSelector("autorelease");
    private static readonly IntPtr PerformAfterSelector =
        ObjCRuntime.RegisterSelector("performSelector:withObject:afterDelay:");

    /// <summary>[class alloc]: an instance not initialized yet.</summary>
    public static IntPtr Alloc(IntPtr objCClass) => Send(objCClass, AllocSelector);

    /// <summary>[instance init].</summary>
    public static IntPtr Init(IntPtr instance) => Send(instance, InitSelector);

    /// <summary>[class new]: an instance made and initialized, owned by the caller.</summary>
    public static IntPtr New(IntPtr objCClass) => Send(objCClass, NewSelector);

    /// <summary>[instance retain].</summary>
    public static IntPtr Retain(IntPtr instance) => Send(instance, RetainSelector);

    /// <summary>[instance release]; nothing for a null instance.</summary>
    public static void Release(IntPtr instance)
    {
        if (instance != IntPtr.Zero)
            ((delegate* unmanaged<IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(instance, ReleaseSelector);
    }

    /// <summary>Ends a dealloc of <paramref name="instance"/>'s class, made right under NSObject: frees it.</summary>
    public static void PassOnDeallocate(IntPtr instance, IntPtr selector)
    {
        var super = new ObjCSuper { Receiver = instance, Superclass = ObjCRuntime.GetClass("NSObject") };
        ((delegate* unmanaged<ObjCSuper*, IntPtr, void>)ObjCRuntime.MessageSendSuper)(&super, selector);
    }

    /// <summary>[instance autorelease]: released with the pool in effect; answers the instance.</summary>
    public static IntPtr Autorelease(IntPtr instance) => Send(instance, AutoreleaseSelector);

    /// <summary>Sends <paramref name="selector"/>, a method of one object, to <paramref name="receiver"/> from the
    /// calling thread's run loop, once it is done with what it does now.</summary>
    public static void PerformLater(IntPtr receiver, string selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, double, void>)ObjCRuntime.MessageSend)(receiver,
            PerformAfterSelector, ObjCRuntime.RegisterSelector(selector), IntPtr.Zero, 0);

    /// <summary>A message with no arguments that answers an object.</summary>
    public static IntPtr Send(IntPtr receiver, IntPtr selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(receiver, selector);

    /// <summary>A message with one object argument and no answer.</summary>
    public static void Send(IntPtr receiver, IntPtr selector, IntPtr argument) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(receiver, selector, argument);

    /// <summary>A message with one boolean argument and no answer.</summary>
    public static void Send(IntPtr receiver, IntPtr selector, bool argument) =>
        ((delegate* unmanaged<IntPtr, IntPtr, byte, void>)ObjCRuntime.MessageSend)(receiver, selector, argument ? (byte)1 : (byte)0);

    /// <summary>A message with no arguments that answers a boolean.</summary>
    public static bool SendForBoolean(IntPtr receiver, IntPtr selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, byte>)ObjCRuntime.MessageSend)(receiver, selector) != 0;

    /// <summary>A message with one object argument that answers a boolean.</summary>
    public static bool SendForBoolean(IntPtr receiver, IntPtr selector, IntPtr argument) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, byte>)ObjCRuntime.MessageSend)(receiver, selector, argument) != 0;

    /// <summary>A message with no arguments that answers a double (a CGFloat or an NSTimeInterval).</summary>
    public static double SendForDouble(IntPtr receiver, IntPtr selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, double>)ObjCRuntime.MessageSend)(receiver, selector);

    /// <summary>A message with one object argument that answers a double.</summary>
    public static double SendForDouble(IntPtr receiver, IntPtr selector, IntPtr argument) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, double>)ObjCRuntime.MessageSend)(receiver, selector, argument);

    /// <summary>A message with no arguments that answers an integer (an NSInteger or NSUInteger).</summary>
    public static nint SendForInteger(IntPtr receiver, IntPtr selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, nint>)ObjCRuntime.MessageSend)(receiver, selector);
}
