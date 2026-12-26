using System.Runtime.InteropServices;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;

namespace Adamantium.EngineTests;

/// <summary>A vertex declared in another order than it lies in memory.</summary>
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct VertexWithFieldsOutOfOrder
{
    [FieldOffset(20)]
    [VertexInputElement("BLENDINDICES")]
    public uint Bone;

    [FieldOffset(0)]
    [VertexInputElement("POSITION")]
    public Vector3<float> Position;

    [FieldOffset(12)]
    [VertexInputElement("TEXCOORD")]
    public Vector2<float> Texture;
}
