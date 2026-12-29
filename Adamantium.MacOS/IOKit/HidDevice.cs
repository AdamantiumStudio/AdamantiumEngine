using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;

namespace Adamantium.MacOS.IOKit;

/// <summary>An input device open beside whatever else reads it (IOHIDDevice): its elements as it last reported them.
/// Not for several threads at once.</summary>
public sealed class HidDevice : IDisposable
{
    private const string IOKitFramework = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    // kIOHIDElementTypeInput_ScanCodes: the last of the input types.
    private const uint LastInputType = 4;

    // kIOReturnNotPermitted.
    private const int NotPermitted = unchecked((int)0xE00002E2);

    private IntPtr _device;
    private readonly IntPtr _elements;

    private HidDevice(IntPtr device)
    {
        _device = device;
        _elements = IOHIDDeviceCopyMatchingElements(device, IntPtr.Zero, 0);
    }

    /// <summary>Opens the device with these numbers; null when there is none, when there are several to tell apart, or
    /// when it may not be read, <paramref name="isRefused"/> then: with no permission (<see cref="HidAccess"/>), or
    /// with one given after the program started.</summary>
    public static HidDevice Open(int vendorId, int productId, out bool isRefused)
    {
        isRefused = false;
        var service = HidDevices.FindOnly(vendorId, productId);
        if (service == 0)
            return null;

        var device = IOHIDDeviceCreate(IntPtr.Zero, service);
        HidDevices.Release(service);
        if (device == IntPtr.Zero)
            return null;

        var opened = IOHIDDeviceOpen(device, 0);
        if (opened == 0)
            return new HidDevice(device);

        isRefused = opened == NotPermitted;
        CoreGraphicsInterop.Release(device);
        return null;
    }

    /// <summary>The device's input element of this usage; zero when it has none.</summary>
    public IntPtr FindInput(uint usagePage, uint usage)
    {
        var count = _elements == IntPtr.Zero ? 0 : CFArrayGetCount(_elements);
        for (nint index = 0; index < count; index++)
        {
            var element = CFArrayGetValueAtIndex(_elements, index);
            if (IOHIDElementGetType(element) <= LastInputType && IOHIDElementGetUsagePage(element) == usagePage
                && IOHIDElementGetUsage(element) == usage)
                return element;
        }

        return IntPtr.Zero;
    }

    /// <summary>What an element <see cref="FindInput"/> found last said; false once the device is gone.</summary>
    public bool TryRead(IntPtr element, out int value)
    {
        value = 0;
        if (_device == IntPtr.Zero || element == IntPtr.Zero
            || IOHIDDeviceGetValue(_device, element, out var read) != 0 || read == IntPtr.Zero)
            return false;

        value = (int)IOHIDValueGetIntegerValue(read);
        return true;
    }

    public void Dispose()
    {
        if (_device == IntPtr.Zero)
            return;

        IOHIDDeviceClose(_device, 0);
        if (_elements != IntPtr.Zero)
            CoreGraphicsInterop.Release(_elements);

        CoreGraphicsInterop.Release(_device);
        _device = IntPtr.Zero;
    }

    [DllImport(IOKitFramework)]
    private static extern IntPtr IOHIDDeviceCreate(IntPtr allocator, uint service);

    [DllImport(IOKitFramework)]
    private static extern int IOHIDDeviceOpen(IntPtr device, uint options);

    [DllImport(IOKitFramework)]
    private static extern int IOHIDDeviceClose(IntPtr device, uint options);

    [DllImport(IOKitFramework)]
    private static extern IntPtr IOHIDDeviceCopyMatchingElements(IntPtr device, IntPtr matching, uint options);

    [DllImport(IOKitFramework)]
    private static extern int IOHIDDeviceGetValue(IntPtr device, IntPtr element, out IntPtr value);

    [DllImport(IOKitFramework)]
    private static extern nint IOHIDValueGetIntegerValue(IntPtr value);

    [DllImport(IOKitFramework)]
    private static extern uint IOHIDElementGetType(IntPtr element);

    [DllImport(IOKitFramework)]
    private static extern uint IOHIDElementGetUsagePage(IntPtr element);

    [DllImport(IOKitFramework)]
    private static extern uint IOHIDElementGetUsage(IntPtr element);

    [DllImport(CoreFoundation)]
    private static extern nint CFArrayGetCount(IntPtr array);

    [DllImport(CoreFoundation)]
    private static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
}
