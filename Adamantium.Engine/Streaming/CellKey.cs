namespace Adamantium.Engine.Streaming;

/// <summary>One cell of an <see cref="ISpacePartition"/>: its level - nought for a root, one more for each step finer -
/// its place along the partition's two axes at that level, counted from nought, and the face of the space it lies on -
/// one of a cube's six for a sphere cut on a cube, nought for a partition of one face.</summary>
public readonly record struct CellKey(int Level, long X, long Y, int Face = 0)
{
    public override string ToString() => Face == 0 ? $"{Level}: {X}, {Y}" : $"{Face}/{Level}: {X}, {Y}";
}
