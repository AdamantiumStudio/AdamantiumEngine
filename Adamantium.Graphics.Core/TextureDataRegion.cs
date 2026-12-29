namespace Adamantium.Graphics.Core;

/// <summary>One layer and mip level of a texture, from its corner, and where its pixels start in the data copied in.</summary>
public readonly record struct TextureDataRegion(ulong Offset, uint Layer, uint Level, uint Width, uint Height, uint Depth);
