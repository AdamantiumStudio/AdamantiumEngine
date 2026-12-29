using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>UIKit's own field of text, which alone tells the assistive technologies that it is one: UIKit names no such
/// trait (<see cref="UIAccessibility.TraitsOf"/>).</summary>
public static class UITextField
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UITextField");
    private static readonly IntPtr SetSecureSelector = ObjCRuntime.RegisterSelector("setSecureTextEntry:");

    /// <summary>A field owned by the caller; <paramref name="isSecret"/> for a password.</summary>
    public static IntPtr Create(bool isSecret)
    {
        var field = NSObject.New(Class);
        NSObject.Send(field, SetSecureSelector, isSecret);
        return field;
    }
}
