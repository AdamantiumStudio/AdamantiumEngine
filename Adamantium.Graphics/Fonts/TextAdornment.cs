using System.Collections.Generic;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Fonts;

/// <summary>A background or a line of laid-out text: where to draw it, in layout coordinates, and its color.</summary>
public readonly struct TextAdornment
{
    public TextAdornment(TextAdornmentKind kind, RectangleF rect, Color? color)
    {
        Kind = kind;
        Rect = rect;
        Color = color;
        Dashes = null;
    }

    public TextAdornment(TextAdornmentKind kind, RectangleF rect, Color? color, IReadOnlyList<double> dashes)
        : this(kind, rect, color)
    {
        Dashes = dashes;
    }

    public TextAdornmentKind Kind { get; }

    /// <summary>For a squiggle, the band the wave fills: its crests touch the band's long edges, the top and bottom of a
    /// band under horizontal text, the sides of one beside vertical text.</summary>
    public RectangleF Rect { get; }

    /// <summary>Null draws a line in the color of the text it runs under.</summary>
    public Color? Color { get; }

    public object Paint { get; init; }

    /// <summary>The lengths of a line's dashes and gaps, in turn, along its length; null for a solid line.</summary>
    public IReadOnlyList<double> Dashes { get; }
}
