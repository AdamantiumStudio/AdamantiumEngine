using Adamantium.Graphics.Fonts.Layout;

namespace Adamantium.Graphics.Fonts;

/// <summary>A text as a <see cref="TextLayout"/> had laid it out at one moment: laying the layout out again after does
/// not change it. A frame recorded on one thread and drawn on another draws this, not the layout as it is by then.</summary>
public readonly struct LaidText
{
    internal LaidText(LaidOutText text)
    {
        Text = text;
    }

    internal LaidOutText Text { get; }
}
