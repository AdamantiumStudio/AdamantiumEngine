using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.WebGpuTests.Scene;

/// <summary>Where a corner is, in a buffer of its own.</summary>
public struct Place(float x, float y, float z)
{
    [VertexInputElement("POSITION")] public Vector3<float> Position = new(x, y, z);
}
