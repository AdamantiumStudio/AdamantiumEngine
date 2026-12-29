using System;
using Adamantium.Apple.CoreGraphics;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>Paper a printer has.</summary>
public static unsafe class UIPrintPaper
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIPrintPaper");
    private static readonly IntPtr FindBestSelector =
        ObjCRuntime.RegisterSelector("bestPaperForPageSize:withPapersFromArray:");

    /// <summary>The one of <paramref name="papers"/>, an NSArray of them, that suits a page of <paramref name="size"/>,
    /// in points, best.</summary>
    public static IntPtr FindBest(CGSize size, IntPtr papers) =>
        ((delegate* unmanaged<IntPtr, IntPtr, CGSize, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(Class, FindBestSelector,
            size, papers);
}
