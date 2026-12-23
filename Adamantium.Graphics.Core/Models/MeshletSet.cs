using System;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core.Models;

/// <summary>A mesh's triangles split into <see cref="Meshlet"/>s, as mesh shaders draw them: each triangle in one of
/// them, turned as it was.</summary>
public sealed class MeshletSet
{
    /// <summary>The most vertices a meshlet has.</summary>
    public const int MaxVertices = 64;

    /// <summary>The most triangles a meshlet has.</summary>
    public const int MaxTriangles = 124;

    internal MeshletSet(Meshlet[] meshlets, uint[] vertices, uint[] triangles)
    {
        Meshlets = meshlets;
        Vertices = vertices;
        Triangles = triangles;
    }

    public Meshlet[] Meshlets { get; }

    /// <summary>The meshlets' vertices, one meshlet's after another's: each the index of the mesh's vertex it is.
    /// </summary>
    public uint[] Vertices { get; }

    /// <summary>The meshlets' triangles, one meshlet's after another's: the places of its corners among the meshlet's
    /// own vertices, eight bits each, the first in the lowest.</summary>
    public uint[] Triangles { get; }

    /// <summary>Splits <paramref name="triangles"/>, three indices of <paramref name="points"/> each, into meshlets of
    /// neighbors that face much the same way. A triangle that names a corner twice, or one that is no point, is left
    /// out.</summary>
    public static MeshletSet Split(ReadOnlySpan<Vector3<float>> points, ReadOnlySpan<int> triangles) =>
        new MeshletSplitter(points.ToArray(), triangles).Split();
}
