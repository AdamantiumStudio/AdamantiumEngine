using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>The system's sheet the user chooses files in, or a place for them; shown by
/// <see cref="UIViewController.Present"/>. It tells its delegate and goes.</summary>
public static unsafe class UIDocumentPickerViewController
{
    /// <summary>The protocol of its delegate.</summary>
    public const string DelegateProtocol = "UIDocumentPickerDelegate";

    /// <summary>The method of its delegate told of what was chosen: the picker, then an NSArray of NSURLs, each to be
    /// opened by <see cref="NSURL.StartAccess"/>.</summary>
    public const string PickedMethod = "documentPicker:didPickDocumentsAtURLs:";

    /// <summary>The method of its delegate told that nothing was.</summary>
    public const string CanceledMethod = "documentPickerWasCancelled:";

    private static readonly IntPtr Class = UIKitFramework.GetClass("UIDocumentPickerViewController");
    private static readonly IntPtr InitForOpeningSelector =
        ObjCRuntime.RegisterSelector("initForOpeningContentTypes:asCopy:");

    private static readonly IntPtr InitForExportingSelector =
        ObjCRuntime.RegisterSelector("initForExportingURLs:asCopy:");

    private static readonly IntPtr SetDelegateSelector = ObjCRuntime.RegisterSelector("setDelegate:");
    private static readonly IntPtr SetAllowsManySelector = ObjCRuntime.RegisterSelector("setAllowsMultipleSelection:");
    private static readonly IntPtr SetDirectorySelector = ObjCRuntime.RegisterSelector("setDirectoryURL:");

    /// <summary>A picker, owned by the caller, of files or folders where they lie, of the kinds in
    /// <paramref name="types"/>, an NSArray of UTTypes.</summary>
    public static IntPtr CreateForOpening(IntPtr types) => Create(InitForOpeningSelector, types);

    /// <summary>A picker, owned by the caller, of the place to which the files of <paramref name="urls"/>, an NSArray of
    /// NSURLs, are moved; the user may rename them.</summary>
    public static IntPtr CreateForExporting(IntPtr urls) => Create(InitForExportingSelector, urls);

    /// <summary>Has the picker tell <paramref name="told"/>, which it does not retain.</summary>
    public static void SetDelegate(IntPtr picker, IntPtr told) => NSObject.Send(picker, SetDelegateSelector, told);

    /// <summary>Lets several files be chosen at once.</summary>
    public static void SetAllowsMany(IntPtr picker, bool many) => NSObject.Send(picker, SetAllowsManySelector, many);

    /// <summary>Sets the folder the picker opens in; without, it is the one it was in last.</summary>
    public static void SetFolder(IntPtr picker, string folder) =>
        NSObject.Send(picker, SetDirectorySelector, NSURL.Create(folder));

    private static IntPtr Create(IntPtr selector, IntPtr array) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, byte, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(Class),
            selector, array, 0);
}
