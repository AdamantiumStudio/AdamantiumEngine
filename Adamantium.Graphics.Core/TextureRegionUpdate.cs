using System;

namespace Adamantium.Graphics.Core;

/// <summary>New pixels for one rectangle of one layer and mip level of a texture, tightly packed rows in the texture's
/// own format - of NV12, the rectangle's Y' rows then its CbCr rows, its edges even.</summary>
public readonly record struct TextureRegionUpdate(
    uint Layer,
    uint Level,
    int X,
    int Y,
    uint Width,
    uint Height,
    ReadOnlyMemory<byte> Pixels);
