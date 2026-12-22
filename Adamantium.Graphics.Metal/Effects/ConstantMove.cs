namespace Adamantium.Graphics.Metal.Effects;

/// <summary>Bytes of a constant buffer that a Metal shader reads at another place than SPIR-V does.</summary>
internal readonly record struct ConstantMove(uint From, uint To, uint Size);
