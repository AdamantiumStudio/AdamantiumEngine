using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core.Models;

/// <summary>A small piece of a mesh, drawn or left out whole: its share of a <see cref="MeshletSet"/>'s vertices and
/// triangles, and what tells whether any of it can be seen. Laid out as the shaders' <c>Meshlet</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Meshlet
{
    /// <summary>The middle of a sphere round its vertices, in the mesh's space.</summary>
    public Vector3<float> Center { get; init; }

    /// <summary>The radius of that sphere.</summary>
    public float Radius { get; init; }

    /// <summary>The way its triangles face on the whole, of unit length.</summary>
    public Vector3<float> Axis { get; init; }

    /// <summary>The cosine of the widest angle between <see cref="Axis"/> and the way one of its triangles faces; 0 or
    /// less when they face so far apart that some may be seen from anywhere.</summary>
    public float SpreadCosine { get; init; }

    /// <summary>Its first vertex in <see cref="MeshletSet.Vertices"/>.</summary>
    public uint FirstVertex { get; init; }

    /// <summary>Its first triangle in <see cref="MeshletSet.Triangles"/>.</summary>
    public uint FirstTriangle { get; init; }

    public uint VertexCount { get; init; }

    public uint TriangleCount { get; init; }
}
