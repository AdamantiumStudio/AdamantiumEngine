namespace Adamantium.Fonts.Tables.Layout;

/// <summary>A pair of adjustments; a structure, as a kerning table of a large font holds over a million.</summary>
internal readonly struct Class2Record
{
    /// <summary>
    /// Positioning for first glyph — empty if valueFormat1 = 0.
    /// </summary>
    public ValueRecord Value1 { get; init; }

    /// <summary>
    /// Positioning for second glyph — empty if valueFormat2 = 0.
    /// </summary>
    public ValueRecord Value2 { get; init; }
}
