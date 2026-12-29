using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A corner given straight in clip space with its color, for a draw that covers a target by itself.</summary>
internal struct ClipVertex
{
    [VertexInputElement("POSITION")] public Vector2F Position;
    [VertexInputElement("COLOR")] public Vector4F Color;
}
