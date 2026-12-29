using System.Runtime.InteropServices;
using Adamantium.Graphics.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>What a ray reads of a copy beside its <see cref="MeshInstance"/>: where its mesh is, and how it stops the
/// ray. Laid out as <c>RayMesh</c> of <c>Rays.fxh</c>.</summary>
/// <param name="Vertices">The address of its vertices, <see cref="Graphics.Core.Vertices.MeshVertex"/>.</param>
/// <param name="Indices">The address of its triangles' corners, three to each.</param>
/// <param name="PreviousVertices">The address of where its vertices stood in the previous pose, three numbers to each;
/// 0 for a mesh no joints bend.</param>
/// <param name="IsSeeThrough">Not 0: seen through by its alpha.</param>
/// <param name="IsPhysical">Not 0: lit by the PBR model, else by the simple one.</param>
/// <param name="CulledTurn">Which triangles are not drawn: 1 those that turn clockwise as they are seen, -1 the others,
/// 0 none.</param>
/// <param name="Reserved">Always 0: no byte is left unsaid, for equal ones to be told by their bytes.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct RayMesh(
    ulong Vertices,
    ulong Indices,
    ulong PreviousVertices,
    uint IsSeeThrough,
    uint IsPhysical,
    float CulledTurn,
    uint Reserved = 0);
