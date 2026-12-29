using System.Runtime.InteropServices;

namespace Adamantium.Engine.MetalTests;

/// <summary>A picture of macOS in an IOSurface, as VideoToolbox and Chromium give theirs, written by the processor.</summary>
internal sealed unsafe partial class SystemPicture : IDisposable
{
    public const uint Bgra = 0x42475241;
    public const uint Nv12 = 0x34323076;
    public const uint Gray = 0x4C303038;

    private const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    private readonly nint _buffer;

    public SystemPicture(int width, int height, uint format)
    {
        var libraries = NativeLibrary.Load(CoreFoundation);
        var pictures = NativeLibrary.Load(CoreVideo);
        var key = *(nint*)NativeLibrary.GetExport(pictures, "kCVPixelBufferIOSurfacePropertiesKey");
        var keyCalls = NativeLibrary.GetExport(libraries, "kCFTypeDictionaryKeyCallBacks");
        var valueCalls = NativeLibrary.GetExport(libraries, "kCFTypeDictionaryValueCallBacks");
        var any = CreateDictionary(0, null, null, 0, keyCalls, valueCalls);
        var attributes = CreateDictionary(0, &key, &any, 1, keyCalls, valueCalls);
        var result = Create(0, width, height, format, attributes, out _buffer);
        Release(attributes);
        Release(any);
        if (result != 0)
        {
            throw new InvalidOperationException($"CoreVideo made no {width}x{height} picture: {result}.");
        }
    }

    public nint Surface => GetSurface(_buffer);

    /// <summary>Repeats <paramref name="texel"/> over a rectangle of one plane.</summary>
    public void Fill(int plane, int x, int y, int width, int height, params byte[] texel)
    {
        Lock(_buffer, 0);
        var start = GetPlaneAddress(_buffer, plane);
        var stride = GetPlaneStride(_buffer, plane);
        for (var row = y; row < y + height; row++)
        {
            for (var column = x; column < x + width; column++)
            {
                texel.CopyTo(new Span<byte>(start + row * stride + column * texel.Length, texel.Length));
            }
        }

        Unlock(_buffer, 0);
    }

    public void Dispose() => Release(_buffer);

    [LibraryImport(CoreFoundation, EntryPoint = "CFDictionaryCreate")]
    private static partial nint CreateDictionary(nint allocator, nint* keys, nint* values, nint count, nint keyCalls,
        nint valueCalls);

    [LibraryImport(CoreFoundation, EntryPoint = "CFRelease")]
    private static partial void Release(nint resource);

    [LibraryImport(CoreVideo, EntryPoint = "CVPixelBufferCreate")]
    private static partial int Create(nint allocator, nint width, nint height, uint format, nint attributes,
        out nint buffer);

    [LibraryImport(CoreVideo, EntryPoint = "CVPixelBufferGetIOSurface")]
    private static partial nint GetSurface(nint buffer);

    [LibraryImport(CoreVideo, EntryPoint = "CVPixelBufferLockBaseAddress")]
    private static partial int Lock(nint buffer, ulong flags);

    [LibraryImport(CoreVideo, EntryPoint = "CVPixelBufferUnlockBaseAddress")]
    private static partial int Unlock(nint buffer, ulong flags);

    [LibraryImport(CoreVideo, EntryPoint = "CVPixelBufferGetBaseAddressOfPlane")]
    private static partial byte* GetPlaneAddress(nint buffer, nint plane);

    [LibraryImport(CoreVideo, EntryPoint = "CVPixelBufferGetBytesPerRowOfPlane")]
    private static partial nint GetPlaneStride(nint buffer, nint plane);
}
