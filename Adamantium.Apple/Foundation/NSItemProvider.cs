using System;
using System.IO;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>One thing carried between applications, as a drag does: the same content in several types, made or read
/// once it is asked for.</summary>
public static unsafe class NSItemProvider
{
    /// <summary>The protocol of an object that gives its content to <see cref="RegisterObject"/>.</summary>
    public const string WritingProtocol = "NSItemProviderWriting";

    /// <summary>The method, of the object and of its class, that answers the types of its content.</summary>
    public const string WritableTypesMethod = "writableTypeIdentifiersForItemProvider";

    /// <summary>The method that makes the content of one type, and tells the block it is given
    /// (<see cref="Give"/>).</summary>
    public const string WriteMethod = "loadDataWithTypeIdentifier:forItemProviderCompletionHandler:";

    /// <summary>The type of a link, which a file has too.</summary>
    public const string LinkType = "public.url";

    // Every application may see it; the file may be opened where it is.
    private const nint VisibleToAll = 0;
    private const nint OpenInPlace = 1;

    private static readonly IntPtr Class = ObjCFrameworks.GetClass("NSItemProvider");
    private static readonly IntPtr InitWithFileSelector = ObjCRuntime.RegisterSelector("initWithContentsOfURL:");
    private static readonly IntPtr RegisterObjectSelector = ObjCRuntime.RegisterSelector("registerObject:visibility:");
    private static readonly IntPtr TypesSelector = ObjCRuntime.RegisterSelector("registeredTypeIdentifiers");
    private static readonly IntPtr TypesWithOptionsSelector =
        ObjCRuntime.RegisterSelector("registeredTypeIdentifiersWithFileOptions:");

    private static readonly IntPtr SuggestedNameSelector = ObjCRuntime.RegisterSelector("suggestedName");
    private static readonly IntPtr SetSuggestedNameSelector = ObjCRuntime.RegisterSelector("setSuggestedName:");
    private static readonly IntPtr LoadObjectSelector =
        ObjCRuntime.RegisterSelector("loadObjectOfClass:completionHandler:");

    private static readonly IntPtr LoadDataSelector =
        ObjCRuntime.RegisterSelector("loadDataRepresentationForTypeIdentifier:completionHandler:");

    private static readonly IntPtr LoadFileInPlaceSelector =
        ObjCRuntime.RegisterSelector("loadInPlaceFileRepresentationForTypeIdentifier:completionHandler:");

    /// <summary>One of nothing yet, owned by the caller.</summary>
    public static IntPtr Create() => NSObject.New(Class);

    /// <summary>One of the file at <paramref name="path"/>, with its name, owned by the caller; null when there is none.
    /// </summary>
    public static IntPtr CreateOfFile(string path)
    {
        var provider = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(
            NSObject.Alloc(Class), InitWithFileSelector, NSURL.Create(path));
        if (provider != IntPtr.Zero)
        {
            var name = NSString.Create(Path.GetFileName(path));
            NSObject.Send(provider, SetSuggestedNameSelector, name);
            NSObject.Release(name);
        }

        return provider;
    }

    /// <summary>Adds the content of <paramref name="source"/>, which conforms to <see cref="WritingProtocol"/> and is
    /// retained, for every application.</summary>
    public static void RegisterObject(IntPtr provider, IntPtr source) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, nint, void>)ObjCRuntime.MessageSend)(provider,
            RegisterObjectSelector, source, VisibleToAll);

    /// <summary>The types of its content, the truest first.</summary>
    public static string[] TypesOf(IntPtr provider) => NSArray.ToStrings(NSObject.Send(provider, TypesSelector));

    /// <summary>The types it has as a file that may be opened where it is.</summary>
    public static string[] TypesInPlaceOf(IntPtr provider) =>
        NSArray.ToStrings(((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr>)ObjCRuntime.MessageSend)(provider,
            TypesWithOptionsSelector, OpenInPlace));

    /// <summary>What a file of it would be called, without the extension or with it; null for nothing.</summary>
    public static string SuggestedNameOf(IntPtr provider) =>
        NSString.ToManaged(NSObject.Send(provider, SuggestedNameSelector));

    /// <summary>Reads its content of <paramref name="type"/>; <paramref name="onLoaded"/>, a block, is given an NSData
    /// and an NSError, either null, on a thread of the system's.</summary>
    public static void LoadData(IntPtr provider, string type, IntPtr onLoaded) =>
        Load(provider, LoadDataSelector, type, onLoaded);

    /// <summary>Reads its content of <see cref="LinkType"/>; <paramref name="onLoaded"/>, a block, is given an NSURL and
    /// an NSError, either null, on a thread of the system's.</summary>
    public static void LoadLink(IntPtr provider, IntPtr onLoaded) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(provider,
            LoadObjectSelector, NSURL.Class, onLoaded);

    /// <summary>Asks for the file itself; <paramref name="onLoaded"/>, a block, is given the NSURL, whether it is the
    /// file and no copy, gone when the block returns (a BOOL), and an NSError, on a thread of the system's.</summary>
    public static void LoadFileInPlace(IntPtr provider, string type, IntPtr onLoaded) =>
        Load(provider, LoadFileInPlaceSelector, type, onLoaded);

    /// <summary>Answers <see cref="WriteMethod"/>: gives <paramref name="data"/>, an NSData, to the block it was called
    /// with; a null one for what could not be made.</summary>
    public static void Give(IntPtr completionHandler, IntPtr data) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)ObjCBlock.FunctionOf(completionHandler))(completionHandler,
            data, IntPtr.Zero);

    private static void Load(IntPtr provider, IntPtr selector, string type, IntPtr onLoaded)
    {
        var nsType = NSString.Create(type);
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(provider, selector,
            nsType, onLoaded);
        NSObject.Release(nsType);
    }
}
