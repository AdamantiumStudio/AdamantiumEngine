using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>What a ray reads of a copy beside its <see cref="MeshInstance"/>: where its mesh is, and how it stops the
/// ray. Laid out as <c>RayMesh</c> of <c>Rays.fxh</c>.</summary>
/// <param name="Vertices">The address of its vertices, <see cref="Graphics.Core.Vertices.MeshVertex"/>.</param>
/// <param name="Indices">The address of its triangles' corners, three to each.</param>
/// <param name="IsSeeThrough">Not 0: seen through by its alpha.</param>
/// <param name="IsPhysical">Not 0: lit by the PBR model, else by the simple one.</param>
/// <param name="CulledTurn">Which triangles are not drawn: 1 those that turn clockwise as they are seen, -1 the others,
/// 0 none.</param>
[StructLayout(LayoutKind.Sequential, Size = 32)]
internal readonly record struct RayMesh(
    ulong Vertices,
    ulong Indices,
    uint IsSeeThrough,
    uint IsPhysical,
    float CulledTurn);
