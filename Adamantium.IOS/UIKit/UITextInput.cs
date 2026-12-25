using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>What a responder that takes text (UITextInput) needs of UIKit's own: how to find words in its text, and
/// whom to tell when the text changes by other hands than the keyboard's.</summary>
public static unsafe class UITextInput
{
    private static readonly IntPtr TokenizerClass = UIKitFramework.GetClass("UITextInputStringTokenizer");
    private static readonly IntPtr InitWithInputSelector = ObjCRuntime.RegisterSelector("initWithTextInput:");
    private static readonly IntPtr TextWillChangeSelector = ObjCRuntime.RegisterSelector("textWillChange:");
    private static readonly IntPtr TextDidChangeSelector = ObjCRuntime.RegisterSelector("textDidChange:");
    private static readonly IntPtr SelectionWillChangeSelector = ObjCRuntime.RegisterSelector("selectionWillChange:");
    private static readonly IntPtr SelectionDidChangeSelector = ObjCRuntime.RegisterSelector("selectionDidChange:");

    /// <summary>What finds words and lines in the text of <paramref name="responder"/>, which it does not retain; owned
    /// by the caller.</summary>
    public static IntPtr CreateTokenizer(IntPtr responder) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(NSObject.Alloc(TokenizerClass),
            InitWithInputSelector, responder);

    /// <summary>Tells <paramref name="inputDelegate"/>, null for none, that the text of <paramref name="responder"/>
    /// and its selection are about to change.</summary>
    public static void TellChanging(IntPtr inputDelegate, IntPtr responder)
    {
        NSObject.Send(inputDelegate, TextWillChangeSelector, responder);
        NSObject.Send(inputDelegate, SelectionWillChangeSelector, responder);
    }

    /// <summary>The same once they have.</summary>
    public static void TellChanged(IntPtr inputDelegate, IntPtr responder)
    {
        NSObject.Send(inputDelegate, SelectionDidChangeSelector, responder);
        NSObject.Send(inputDelegate, TextDidChangeSelector, responder);
    }
}
