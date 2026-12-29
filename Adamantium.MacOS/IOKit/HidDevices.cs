using System;
using System.Runtime.InteropServices;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.Foundation;

namespace Adamantium.MacOS.IOKit;

/// <summary>The input devices a Mac has (IOHIDDevice), by what they say of themselves.</summary>
public static class HidDevices
{
    private const string IOKitFramework = "/System/Library/Frameworks/IOKit.framework/IOKit";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    // kCFNumberSInt32Type.
    private const nint SInt32 = 3;

    /// <summary>The numbers its maker gives the device called <paramref name="product"/>; false when none is called so,
    /// or when two that differ are.</summary>
    public static bool TryFind(string product, out int vendorId, out int productId)
    {
        vendorId = productId = 0;
        // The matching dictionary is the call's to release.
        if (string.IsNullOrEmpty(product)
            || IOServiceGetMatchingServices(0, IOServiceMatching("IOHIDDevice"), out var devices) != 0)
            return false;

        var found = false;
        for (var device = IOIteratorNext(devices); device != 0; device = IOIteratorNext(devices))
        {
            var isIt = TextOf(device, "Product") == product;
            var vendor = isIt ? NumberOf(device, "VendorID") : 0;
            var number = isIt ? NumberOf(device, "ProductID") : 0;
            IOObjectRelease(device);
            if (!isIt)
                continue;

            if (found && (vendor, number) != (vendorId, productId))
            {
                found = false;
                break;
            }

            (vendorId, productId, found) = (vendor, number, true);
        }

        IOObjectRelease(devices);
        return found;
    }

    // The one device with these numbers, the caller's to release; 0 for none or for several.
    internal static uint FindOnly(int vendorId, int productId)
    {
        if (IOServiceGetMatchingServices(0, IOServiceMatching("IOHIDDevice"), out var devices) != 0)
            return 0;

        uint found = 0;
        for (var device = IOIteratorNext(devices); device != 0; device = IOIteratorNext(devices))
        {
            if (NumberOf(device, "VendorID") != vendorId || NumberOf(device, "ProductID") != productId)
            {
                IOObjectRelease(device);
                continue;
            }

            if (found != 0)
            {
                IOObjectRelease(device);
                IOObjectRelease(found);
                found = 0;
                break;
            }

            found = device;
        }

        IOObjectRelease(devices);
        return found;
    }

    internal static void Release(uint device) => IOObjectRelease(device);

    private static string TextOf(uint device, string key)
    {
        var value = PropertyOf(device, key);
        if (value == IntPtr.Zero)
            return null;

        var text = CFGetTypeID(value) == CFStringGetTypeID() ? NSString.ToManaged(value) : null;
        CoreGraphicsInterop.Release(value);
        return text;
    }

    private static int NumberOf(uint device, string key)
    {
        var value = PropertyOf(device, key);
        if (value == IntPtr.Zero)
            return 0;

        var number = 0;
        if (CFGetTypeID(value) == CFNumberGetTypeID())
            CFNumberGetValue(value, SInt32, out number);

        CoreGraphicsInterop.Release(value);
        return number;
    }

    private static IntPtr PropertyOf(uint device, string key)
    {
        var name = NSString.Create(key);
        var value = IORegistryEntryCreateCFProperty(device, name, IntPtr.Zero, 0);
        NSObject.Release(name);
        return value;
    }

    [DllImport(IOKitFramework)]
    private static extern IntPtr IOServiceMatching([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(IOKitFramework)]
    private static extern int IOServiceGetMatchingServices(uint mainPort, IntPtr matching, out uint existing);

    [DllImport(IOKitFramework)]
    private static extern uint IOIteratorNext(uint iterator);

    [DllImport(IOKitFramework)]
    private static extern int IOObjectRelease(uint device);

    [DllImport(IOKitFramework)]
    private static extern IntPtr IORegistryEntryCreateCFProperty(uint entry, IntPtr key, IntPtr allocator,
        uint options);

    [DllImport(CoreFoundation)]
    private static extern nuint CFGetTypeID(IntPtr value);

    [DllImport(CoreFoundation)]
    private static extern nuint CFStringGetTypeID();

    [DllImport(CoreFoundation)]
    private static extern nuint CFNumberGetTypeID();

    [DllImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CFNumberGetValue(IntPtr number, nint type, out int value);
}
