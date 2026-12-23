using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.MetalTests;

/// <summary>What a ray of <see cref="RayTracingTests"/> met, as the shader writes it; the distance is -1 for
/// nothing.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct MetTriangle(Vector3<float> Normal, float Distance, Vector3<float> Tangent,
    float BitangentSide, Vector2<float> Texture, uint Instance, uint Triangle);
