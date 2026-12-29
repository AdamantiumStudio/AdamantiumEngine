using Adamantium.Imaging;

namespace Adamantium.Graphics.Core.Vertices;

/// <summary>One input of a vertex shader: the format of a field of a vertex structure and where the field lies in it.</summary>
public readonly record struct VertexInput(PixelFormat Format, uint Offset);
