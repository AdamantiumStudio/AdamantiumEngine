using Adamantium.Graphics.Fonts;
using Adamantium.UI.Core;

namespace Adamantium.UI.Controls.Text;

/// <summary>A block of text, as a presenter that shows its content as text sees it: what it says, how it is aligned and
/// how its lines run.</summary>
public interface ITextBlock : IMeasurableComponent
{
    /// <summary>How its lines stand across it.</summary>
    HorizontalTextAlignment HorizontalTextAlignment { get; set; }

    /// <summary>How its lines stand down it.</summary>
    VerticalTextAlignment VerticalTextAlignment { get; set; }

    /// <summary>Says what <paramref name="content"/> calls itself: a string as it is, anything else in the
    /// application's language, asked again when the language changes.</summary>
    void Say(object content);

    /// <summary>Takes how its lines run from what shows it: each one given is set, each one not given lets go of what
    /// was set before.</summary>
    void TakeLines(TextWrapping wrapping, int maxLines, bool balanceLines);

    /// <summary>Lets go of any text selected in it.</summary>
    void LetSelectionGo();
}
