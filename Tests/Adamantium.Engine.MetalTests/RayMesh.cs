using System.Runtime.InteropServices;

namespace Adamantium.Engine.MetalTests;

/// <summary>Where the vertices and indices of a copy's mesh are, as <c>Rays.fxh</c> reads it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct RayMesh(ulong Vertices, ulong Indices);
