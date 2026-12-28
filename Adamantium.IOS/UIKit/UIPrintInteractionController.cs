using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>The system's sheet the user picks a printer in and prints from. There is one for the application, set up
/// anew for each job.</summary>
public static unsafe class UIPrintInteractionController
{
    /// <summary>The protocol of its delegate.</summary>
    public const string DelegateProtocol = "UIPrintInteractionControllerDelegate";

    /// <summary>The method of its delegate asked for the UIViewController the sheet comes up over.</summary>
    public const string ParentMethod = "printInteractionControllerParentViewController:";

    /// <summary>The method of its delegate asked for the paper to print on: the controller, then an NSArray of the
    /// printer's, of which it returns one (<see cref="UIPrintPaper.FindBest"/>).</summary>
    public const string ChoosePaperMethod = "printInteractionController:choosePaper:";

    private static readonly IntPtr Class = UIKitFramework.GetClass("UIPrintInteractionController");
    private static readonly IntPtr IsAvailableSelector = ObjCRuntime.RegisterSelector("isPrintingAvailable");
    private static readonly IntPtr SharedSelector = ObjCRuntime.RegisterSelector("sharedPrintController");
    private static readonly IntPtr SetDelegateSelector = ObjCRuntime.RegisterSelector("setDelegate:");
    private static readonly IntPtr SetInfoSelector = ObjCRuntime.RegisterSelector("setPrintInfo:");
    private static readonly IntPtr SetItemSelector = ObjCRuntime.RegisterSelector("setPrintingItem:");
    private static readonly IntPtr SetShowsCopiesSelector = ObjCRuntime.RegisterSelector("setShowsNumberOfCopies:");
    private static readonly IntPtr SetShowsOrientationSelector =
        ObjCRuntime.RegisterSelector("setShowsPaperOrientation:");

    private static readonly IntPtr PresentSelector =
        ObjCRuntime.RegisterSelector("presentAnimated:completionHandler:");

    private static readonly IntPtr DismissSelector = ObjCRuntime.RegisterSelector("dismissAnimated:");

    /// <summary>Whether the device can print.</summary>
    public static bool IsAvailable => NSObject.SendForBoolean(Class, IsAvailableSelector);

    /// <summary>The application's own.</summary>
    public static IntPtr Shared => NSObject.Send(Class, SharedSelector);

    /// <summary>Has the controller ask and tell <paramref name="told"/>, which it does not retain.</summary>
    public static void SetDelegate(IntPtr controller, IntPtr told) =>
        NSObject.Send(controller, SetDelegateSelector, told);

    /// <summary>Sets what the sheet starts from, of <see cref="UIPrintInfo.Create"/>.</summary>
    public static void SetInfo(IntPtr controller, IntPtr info) => NSObject.Send(controller, SetInfoSelector, info);

    /// <summary>Sets what is printed: an NSData or an NSURL of a PDF or a picture; none lets go of the last.</summary>
    public static void SetItem(IntPtr controller, IntPtr item) => NSObject.Send(controller, SetItemSelector, item);

    /// <summary>Whether the sheet asks for the number of copies.</summary>
    public static void SetShowsCopies(IntPtr controller, bool shows) =>
        NSObject.Send(controller, SetShowsCopiesSelector, shows);

    /// <summary>Whether the sheet asks which way up the paper is.</summary>
    public static void SetShowsOrientation(IntPtr controller, bool shows) =>
        NSObject.Send(controller, SetShowsOrientationSelector, shows);

    /// <summary>Brings the sheet up; false when it cannot be. Once the user is done <paramref name="onDone"/>, a block,
    /// is called: with the controller, whether it was printed, and an NSError or none.</summary>
    public static bool Present(IntPtr controller, IntPtr onDone) =>
        ((delegate* unmanaged<IntPtr, IntPtr, byte, IntPtr, byte>)ObjCRuntime.MessageSend)(controller, PresentSelector,
            1, onDone) != 0;

    /// <summary>Has the sheet go, as if the user had canceled it.</summary>
    public static void Dismiss(IntPtr controller) => NSObject.Send(controller, DismissSelector, true);
}
