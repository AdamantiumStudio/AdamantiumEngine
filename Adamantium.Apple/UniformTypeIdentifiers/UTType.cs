using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.UniformTypeIdentifiers;

/// <summary>The kinds of file the system tells apart.</summary>
public static unsafe class UTType
{
    /// <summary>The kind of every file, and of every folder that looks like one.</summary>
    public const string Item = "public.item";

    /// <summary>The kind of a folder.</summary>
    public const string Folder = "public.folder";

    private static readonly IntPtr Framework = NativeLibrary.Load(
        "/System/Library/Frameworks/UniformTypeIdentifiers.framework/UniformTypeIdentifiers");

    private static readonly IntPtr Class = ObjCFrameworks.GetClass("UTType");
    private static readonly IntPtr TypeWithIdentifierSelector = ObjCRuntime.RegisterSelector("typeWithIdentifier:");
    private static readonly IntPtr TypeWithExtensionSelector =
        ObjCRuntime.RegisterSelector("typeWithFilenameExtension:");

    /// <summary>The kind of an identifier, such as <see cref="Folder"/>, autoreleased; null for one the system does not
    /// know.</summary>
    public static IntPtr FromIdentifier(string identifier) => Find(TypeWithIdentifierSelector, identifier);

    /// <summary>The kinds of these extensions, without the dot, as an NSArray, autoreleased. One the system does not
    /// know gets a kind of its own; one that is no extension, such as "tar.gz", is left out.</summary>
    public static IntPtr FromExtensions(IEnumerable<string> extensions)
    {
        var types = new List<IntPtr>();
        foreach (var extension in extensions)
        {
            var type = Find(TypeWithExtensionSelector, extension);
            if (type != IntPtr.Zero)
            {
                types.Add(type);
            }
        }

        return NSArray.Create(CollectionsMarshal.AsSpan(types));
    }

    private static IntPtr Find(IntPtr selector, string text)
    {
        GC.KeepAlive(Framework);
        var nsText = NSString.Create(text);
        var type = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(Class, selector,
            nsText);
        NSObject.Release(nsText);
        return type;
    }
}
