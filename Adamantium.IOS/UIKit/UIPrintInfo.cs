using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What a job is called and how it is printed, as far as the application says; the user may change it.
/// </summary>
public static unsafe class UIPrintInfo
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UIPrintInfo");
    private static readonly IntPtr CreateSelector = ObjCRuntime.RegisterSelector("printInfo");
    private static readonly IntPtr SetJobNameSelector = ObjCRuntime.RegisterSelector("setJobName:");
    private static readonly IntPtr SetOutputTypeSelector = ObjCRuntime.RegisterSelector("setOutputType:");
    private static readonly IntPtr SetOrientationSelector = ObjCRuntime.RegisterSelector("setOrientation:");
    private static readonly IntPtr SetDuplexSelector = ObjCRuntime.RegisterSelector("setDuplex:");

    /// <summary>The info, autoreleased, of a job called <paramref name="jobName"/>.</summary>
    public static IntPtr Create(string jobName, UIPrintInfoOutputType outputType, UIPrintInfoOrientation orientation,
        UIPrintInfoDuplex duplex)
    {
        var info = NSObject.Send(Class, CreateSelector);
        var name = NSString.Create(jobName);
        NSObject.Send(info, SetJobNameSelector, name);
        NSObject.Release(name);
        Set(info, SetOutputTypeSelector, (nint)outputType);
        Set(info, SetOrientationSelector, (nint)orientation);
        Set(info, SetDuplexSelector, (nint)duplex);
        return info;
    }

    private static void Set(IntPtr info, IntPtr selector, nint value) =>
        ((delegate* unmanaged<IntPtr, IntPtr, nint, void>)ObjCRuntime.MessageSend)(info, selector, value);
}
