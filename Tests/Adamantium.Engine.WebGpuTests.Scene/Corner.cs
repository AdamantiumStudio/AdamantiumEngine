using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.WebGpuTests.Scene;

/// <summary>A corner of a figure: where it is, and where in the picture.</summary>
public struct Corner(float x, float y, float z, float u = 0, float v = 0)
{
    [VertexInputElement("POSITION")] public Vector3<float> Position = new(x, y, z);

    [VertexInputElement("TEXCOORD0")] public Vector2<float> At = new(u, v);
}
