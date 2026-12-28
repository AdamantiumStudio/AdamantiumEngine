using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.IOS.UIKit;

/// <summary>The system's spelling: the dictionaries of the languages it knows and the words the user taught it.
/// </summary>
public static unsafe class UITextChecker
{
    private static readonly IntPtr Class = UIKitFramework.GetClass("UITextChecker");
    private static readonly IntPtr LanguagesSelector = ObjCRuntime.RegisterSelector("availableLanguages");
    private static readonly IntPtr CheckSelector = ObjCRuntime.RegisterSelector(
        "rangeOfMisspelledWordInString:range:startingAt:wrap:language:");

    private static readonly IntPtr GuessesSelector =
        ObjCRuntime.RegisterSelector("guessesForWordRange:inString:language:");

    private static readonly IntPtr CompletionsSelector =
        ObjCRuntime.RegisterSelector("completionsForPartialWordRange:inString:language:");

    private static readonly IntPtr IgnoreSelector = ObjCRuntime.RegisterSelector("ignoreWord:");
    private static readonly IntPtr LearnSelector = ObjCRuntime.RegisterSelector("learnWord:");

    /// <summary>The languages it checks, as the system names them (en_GB), those of the user first.</summary>
    public static string[] Languages => NSArray.ToStrings(NSObject.Send(Class, LanguagesSelector));

    /// <summary>A checker, owned by the caller; the words it ignores are its own.</summary>
    public static IntPtr Create() => NSObject.New(Class);

    /// <summary>The next misspelled word of <paramref name="text"/> from <paramref name="start"/> on;
    /// <see cref="NSRange.None"/> when there is none.</summary>
    public static NSRange FindMisspelled(IntPtr checker, string text, int start, string language)
    {
        var nsText = NSString.Create(text);
        var nsLanguage = NSString.Create(language);
        var found = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, NSRange, nint, byte, IntPtr, NSRange>)
            ObjCRuntime.MessageSend)(checker, CheckSelector, nsText, new NSRange(0, text.Length), start, 0, nsLanguage);
        NSObject.Release(nsText);
        NSObject.Release(nsLanguage);
        return found;
    }

    /// <summary>What <paramref name="word"/> may have been meant as, the likeliest first.</summary>
    public static string[] Guess(IntPtr checker, string word, string language) =>
        Ask(checker, GuessesSelector, word, language);

    /// <summary>The words <paramref name="start"/> may go on to, the likeliest first; none on any but the main thread.
    /// </summary>
    public static string[] Complete(IntPtr checker, string start, string language) =>
        Ask(checker, CompletionsSelector, start, language);

    /// <summary>Has the checker take <paramref name="word"/> as spelled right.</summary>
    public static void Ignore(IntPtr checker, string word) => Tell(checker, IgnoreSelector, word);

    /// <summary>Adds <paramref name="word"/> to the user's dictionary.</summary>
    public static void Learn(string word) => Tell(Class, LearnSelector, word);

    private static void Tell(IntPtr receiver, IntPtr selector, string word)
    {
        var nsWord = NSString.Create(word);
        NSObject.Send(receiver, selector, nsWord);
        NSObject.Release(nsWord);
    }

    private static string[] Ask(IntPtr checker, IntPtr selector, string word, string language)
    {
        var nsWord = NSString.Create(word);
        var nsLanguage = NSString.Create(language);
        var answer = ((delegate* unmanaged<IntPtr, IntPtr, NSRange, IntPtr, IntPtr, IntPtr>)ObjCRuntime.MessageSend)(
            checker, selector, new NSRange(0, word.Length), nsWord, nsLanguage);
        NSObject.Release(nsWord);
        NSObject.Release(nsLanguage);
        return NSArray.ToStrings(answer);
    }
}
