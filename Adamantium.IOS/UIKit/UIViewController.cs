using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What stands behind the content of a window, or of a sheet over it.</summary>
public static unsafe class UIViewController
{
    private static readonly IntPtr PresentSelector =
        ObjCRuntime.RegisterSelector("presentViewController:animated:completion:");

    private static readonly IntPtr DismissSelector =
        ObjCRuntime.RegisterSelector("dismissViewControllerAnimated:completion:");

    private static readonly IntPtr SetModalSelector = ObjCRuntime.RegisterSelector("setModalInPresentation:");

    /// <summary>Slides <paramref name="sheet"/> in over the window of <paramref name="controller"/>, which retains it.
    /// </summary>
    public static void Present(IntPtr controller, IntPtr sheet) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, byte, IntPtr, void>)ObjCRuntime.MessageSend)(controller,
            PresentSelector, sheet, 1, IntPtr.Zero);

    /// <summary>Slides the sheet over <paramref name="controller"/> out again, then calls <paramref name="onDone"/>, a
    /// block with no arguments.</summary>
    public static void Dismiss(IntPtr controller, IntPtr onDone) =>
        ((delegate* unmanaged<IntPtr, IntPtr, byte, IntPtr, void>)ObjCRuntime.MessageSend)(controller, DismissSelector,
            1, onDone);

    /// <summary>Whether <paramref name="sheet"/> stays until it is answered, and cannot be swiped away.</summary>
    public static void SetIsModal(IntPtr sheet, bool isModal) => NSObject.Send(sheet, SetModalSelector, isModal);
}
