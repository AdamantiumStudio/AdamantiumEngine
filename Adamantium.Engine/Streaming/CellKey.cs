namespace Adamantium.Engine.Streaming;

/// <summary>One cell of an <see cref="ISpacePartition"/>: its level - nought for a root, one more for each step finer -
/// and its place along the partition's two axes at that level, counted from nought.</summary>
public readonly record struct CellKey(int Level, long X, long Y)
{
    public override string ToString() => $"{Level}: {X}, {Y}";
}
