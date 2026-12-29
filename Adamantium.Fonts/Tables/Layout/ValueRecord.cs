namespace Adamantium.Fonts.Tables.Layout
{
    internal class ValueRecord
    {
        /// <summary>The record that moves nothing, shared by every pair without an adjustment.</summary>
        public static readonly ValueRecord Empty = new();

        //All fields are optional

        /// <summary>
        /// Horizontal adjustment for placement, in design units.
        /// </summary>
        public short XPlacement { get; init; }
        
        /// <summary>
        /// Vertical adjustment for placement, in design units.
        /// </summary>
        public short YPlacement { get; init; }
        
        /// <summary>
        /// Horizontal adjustment for advance, in design units — only used for horizontal layout.
        /// </summary>
        public short XAdvance { get; init; }
        
        /// <summary>
        /// Vertical adjustment for advance, in design units — only used for vertical layout.
        /// </summary>
        public short YAdvance { get; init; }
        
        /// <summary>
        /// Offset to Device table (non-variable font) / VariationIndex table (variable font) for horizontal placement,
        /// from beginning of the immediate parent table (SinglePos or PairPosFormat2 lookup subtable,
        /// PairSet table within a PairPosFormat1 lookup subtable) — may be NULL.
        /// </summary>
        public ushort XPlacementDevice { get; init; }
        
        /// <summary>
        /// Offset to Device table (non-variable font) / VariationIndex table (variable font) for vertical placement,
        /// from beginning of the immediate parent table (SinglePos or PairPosFormat2 lookup subtable,
        /// PairSet table within a PairPosFormat1 lookup subtable) — may be NULL.
        /// </summary>
        public ushort YPlacementDevice { get; init; }
        
        /// <summary>
        /// Offset to Device table (non-variable font) / VariationIndex table (variable font) for horizontal advance,
        /// from beginning of the immediate parent table (SinglePos or PairPosFormat2 lookup subtable,
        /// PairSet table within a PairPosFormat1 lookup subtable) — may be NULL.
        /// </summary>
        public ushort XAdvanceDevice { get; init; }
        
        /// <summary>
        /// Offset to Device table (non-variable font) / VariationIndex table (variable font) for vertical advance,
        /// from beginning of the immediate parent table (SinglePos or PairPosFormat2 lookup subtable,
        /// PairSet table within a PairPosFormat1 lookup subtable) — may be NULL.
        /// </summary>
        public ushort YAdvanceDevice { get; init; }

        public int XPlacementVariation { get; init; } = -1;

        public int YPlacementVariation { get; init; } = -1;

        public int XAdvanceVariation { get; init; } = -1;

        public int YAdvanceVariation { get; init; } = -1;
    }
}