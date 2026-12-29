using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.MetalTests;

/// <summary>A ray <see cref="RayTracingTests"/> has a shader send, laid out as the shader reads it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct AskedRay(Vector3<float> From, float Farthest, Vector3<float> Way, float Unused = 0);
