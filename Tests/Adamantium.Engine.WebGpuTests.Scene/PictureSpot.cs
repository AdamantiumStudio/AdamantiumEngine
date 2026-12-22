using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.WebGpuTests.Scene;

/// <summary>Where in the picture a corner is, in a buffer of its own.</summary>
public struct PictureSpot(float u, float v)
{
    [VertexInputElement("TEXCOORD0")] public Vector2<float> At = new(u, v);
}
