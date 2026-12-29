using System;
using System.Collections.Generic;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core.Models;

/// <summary>Grows the meshlets of one <see cref="MeshletSet"/>: each from one triangle, by the neighbor that adds the
/// fewest vertices, lies nearest and faces most alike, until it is full.</summary>
internal sealed class MeshletSplitter
{
    // What a vertex more, and facing the other way, cost against lying one meshlet's radius away.
    private const float VertexCost = 0.5f;
    private const float FacingCost = 0.5f;
    // How far from a meshlet, in radii of a usual one, a triangle that touches none of it may be and still join.
    private const float FarthestStray = 2;
    // The cells along each axis of the curve that puts near triangles near each other.
    private const float CurveCells = 1023;
    // The triangles one vertex brings to choose from: round the middle of a disc or the tip of a cone lie all it has.
    private const int MostBrought = 64;
    private const int NotInMeshlet = -1;

    private readonly Vector3<float>[] _points;
    private readonly int[] _corners;
    private readonly int _triangleCount;
    private readonly Vector3<float>[] _middles;
    private readonly Vector3<float>[] _normals;
    // The triangles round each vertex: those of vertex i from _firstAround[i] up to _firstAround[i + 1].
    private readonly int[] _firstAround;
    private readonly int[] _around;
    // How many triangles round each vertex are in no meshlet yet.
    private readonly int[] _leftAround;
    private readonly bool[] _taken;
    private readonly int[] _placeInMeshlet;
    // The triangles that touch the meshlet being grown, and the last meshlet each was put there for.
    private readonly List<int> _touching = [];
    private readonly int[] _touchedBy;
    private readonly float _usualRadius;

    private readonly List<Meshlet> _meshlets = [];
    private readonly List<uint> _vertices = [];
    private readonly List<uint> _packed;
    private int _firstVertex;
    private int _firstTriangle;
    private Vector3<float> _middleSum;
    private Vector3<float> _normalSum;

    public MeshletSplitter(Vector3<float>[] points, ReadOnlySpan<int> triangles)
    {
        _points = points;
        _corners = KeepSound(triangles, points.Length);
        _triangleCount = _corners.Length / 3;
        _middles = new Vector3<float>[_triangleCount];
        _normals = new Vector3<float>[_triangleCount];
        _packed = new List<uint>(_triangleCount);
        _taken = new bool[_triangleCount];
        _touchedBy = new int[_triangleCount];
        Array.Fill(_touchedBy, -1);
        _placeInMeshlet = new int[points.Length];
        Array.Fill(_placeInMeshlet, NotInMeshlet);
        _firstAround = new int[points.Length + 1];
        _around = new int[_corners.Length];
        _leftAround = new int[points.Length];
        FindNeighbors();
        _usualRadius = MeasureTriangles();
    }

    public MeshletSet Split()
    {
        var next = 0;
        var order = OrderAlongCurve();
        while (true)
        {
            var triangle = FindBest();
            if (triangle < 0)
            {
                while (next < order.Length && _taken[order[next]])
                {
                    next++;
                }

                if (_touching.Count > 0)
                {
                    // Full. The next starts beside it, where the fewest are left: none is stranded there.
                    triangle = FindLoneliest();
                    Finish();
                }
                else if (next == order.Length)
                {
                    Finish();
                    break;
                }
                else
                {
                    triangle = order[next];
                    if (!TakesStray(triangle))
                    {
                        Finish();
                    }
                }
            }

            Take(triangle);
        }

        return new MeshletSet([.. _meshlets], [.. _vertices], [.. _packed]);
    }

    // Without the triangles that cover nothing, and those with a corner that is no point: a file may name one.
    private static int[] KeepSound(ReadOnlySpan<int> triangles, int points)
    {
        var sound = new List<int>(triangles.Length);
        for (var corner = 0; corner + 2 < triangles.Length; corner += 3)
        {
            var first = triangles[corner];
            var second = triangles[corner + 1];
            var third = triangles[corner + 2];
            if (first != second && second != third && third != first
                && first < points && second < points && third < points)
            {
                sound.Add(first);
                sound.Add(second);
                sound.Add(third);
            }
        }

        return [.. sound];
    }

    private void FindNeighbors()
    {
        foreach (var vertex in _corners)
        {
            _leftAround[vertex]++;
        }

        for (var vertex = 0; vertex < _points.Length; vertex++)
        {
            _firstAround[vertex + 1] = _firstAround[vertex] + _leftAround[vertex];
        }

        var filled = new int[_points.Length];
        for (var corner = 0; corner < _corners.Length; corner++)
        {
            var vertex = _corners[corner];
            _around[_firstAround[vertex] + filled[vertex]++] = corner / 3;
        }
    }

    // Each triangle's middle and the way it faces; gives the radius a full meshlet would have were it round and flat.
    private float MeasureTriangles()
    {
        double area = 0;
        for (var triangle = 0; triangle < _triangleCount; triangle++)
        {
            var first = _points[_corners[3 * triangle]];
            var second = _points[_corners[3 * triangle + 1]];
            var third = _points[_corners[3 * triangle + 2]];
            _middles[triangle] = (first + second + third) / 3f;
            var across = Vector3<float>.Cross(second - first, third - first);
            var length = across.Length();
            area += length / 2;
            _normals[triangle] = length > 0 ? across / length : default;
        }

        return _triangleCount == 0
            ? 0
            : (float)Math.Sqrt(area / _triangleCount * MeshletSet.MaxTriangles / Math.PI);
    }

    // The triangles along a curve that fills the mesh's box, so those next to each other on it lie near each other.
    private int[] OrderAlongCurve()
    {
        var least = new Vector3<float>(float.MaxValue, float.MaxValue, float.MaxValue);
        var most = new Vector3<float>(float.MinValue, float.MinValue, float.MinValue);
        foreach (var middle in _middles)
        {
            least = Vector3<float>.Min(least, middle);
            most = Vector3<float>.Max(most, middle);
        }

        var size = most - least;
        var scale = CurveCells / Math.Max(Math.Max(size.X, size.Y), Math.Max(size.Z, float.Epsilon));
        var keys = new uint[_triangleCount];
        var order = new int[_triangleCount];
        for (var triangle = 0; triangle < _triangleCount; triangle++)
        {
            var cell = (_middles[triangle] - least) * scale;
            keys[triangle] = SpreadBits(cell.X) | SpreadBits(cell.Y) << 1 | SpreadBits(cell.Z) << 2;
            order[triangle] = triangle;
        }

        Array.Sort(keys, order);
        return order;
    }

    // The ten bits of a cell's number, two apart.
    private static uint SpreadBits(float cell)
    {
        var bits = (uint)Math.Clamp(cell, 0, CurveCells);
        bits = (bits | bits << 16) & 0x030000FF;
        bits = (bits | bits << 8) & 0x0300F00F;
        bits = (bits | bits << 4) & 0x030C30C3;
        return (bits | bits << 2) & 0x09249249;
    }

    // The best of the triangles that touch the meshlet and still fit; -1 for none. Those taken touch it no more.
    private int FindBest()
    {
        var count = _packed.Count - _firstTriangle;
        var room = MeshletSet.MaxVertices - (_vertices.Count - _firstVertex);
        var middle = count > 0 ? _middleSum / count : default;
        var facing = _normalSum.LengthSquared() > 0 ? Vector3<float>.Normalize(_normalSum) : default;
        var best = -1;
        var leastCost = float.MaxValue;
        for (var place = _touching.Count - 1; place >= 0; place--)
        {
            var triangle = _touching[place];
            if (_taken[triangle])
            {
                _touching[place] = _touching[^1];
                _touching.RemoveAt(_touching.Count - 1);
                continue;
            }

            var added = CountNewVertices(triangle);
            if (added > room || count == MeshletSet.MaxTriangles)
            {
                continue;
            }

            var cost = VertexCost * added
                       + Vector3<float>.Distance(_middles[triangle], middle) / Math.Max(_usualRadius, float.Epsilon)
                       + FacingCost * (1 - Vector3<float>.Dot(_normals[triangle], facing));
            if (cost < leastCost || best < 0)
            {
                leastCost = cost;
                best = triangle;
            }
        }

        return best;
    }

    private int CountNewVertices(int triangle)
    {
        var added = 0;
        for (var corner = 3 * triangle; corner < 3 * triangle + 3; corner++)
        {
            added += _placeInMeshlet[_corners[corner]] == NotInMeshlet ? 1 : 0;
        }

        return added;
    }

    // Of the triangles that touch the meshlet, the one with the fewest left round it.
    private int FindLoneliest()
    {
        var loneliest = _touching[0];
        var fewest = int.MaxValue;
        foreach (var triangle in _touching)
        {
            var left = _leftAround[_corners[3 * triangle]] + _leftAround[_corners[3 * triangle + 1]]
                                                           + _leftAround[_corners[3 * triangle + 2]];
            if (left < fewest)
            {
                fewest = left;
                loneliest = triangle;
            }
        }

        return loneliest;
    }

    // Whether the meshlet, which nothing left touches, takes a triangle that lies apart from it.
    private bool TakesStray(int triangle)
    {
        var count = _packed.Count - _firstTriangle;
        return count == 0 || count < MeshletSet.MaxTriangles
            && CountNewVertices(triangle) <= MeshletSet.MaxVertices - (_vertices.Count - _firstVertex)
            && Vector3<float>.Distance(_middles[triangle], _middleSum / count) <= FarthestStray * _usualRadius;
    }

    private void Take(int triangle)
    {
        var packed = 0u;
        for (var corner = 0; corner < 3; corner++)
        {
            var vertex = _corners[3 * triangle + corner];
            if (_placeInMeshlet[vertex] == NotInMeshlet)
            {
                _placeInMeshlet[vertex] = _vertices.Count - _firstVertex;
                _vertices.Add((uint)vertex);
                Touch(vertex, triangle);
            }

            packed |= (uint)_placeInMeshlet[vertex] << 8 * corner;
            _leftAround[vertex]--;
        }

        _packed.Add(packed);
        _taken[triangle] = true;
        _middleSum += _middles[triangle];
        _normalSum += _normals[triangle];
    }

    // Brings the triangles round a vertex of the one being taken, those nearest it in the mesh's order first.
    private void Touch(int vertex, int taken)
    {
        var first = _firstAround[vertex];
        var end = _firstAround[vertex + 1];
        var before = Array.BinarySearch(_around, first, end - first, taken) - 1;
        var after = before + 2;
        for (var brought = 0; brought < MostBrought && (before >= first || after < end);)
        {
            if (before >= first && Bring(_around[before--]))
            {
                brought++;
            }

            if (after < end && Bring(_around[after++]))
            {
                brought++;
            }
        }
    }

    private bool Bring(int triangle)
    {
        if (_taken[triangle] || _touchedBy[triangle] == _meshlets.Count)
        {
            return false;
        }

        _touchedBy[triangle] = _meshlets.Count;
        _touching.Add(triangle);
        return true;
    }

    // Closes the meshlet being grown, if there is any of it.
    private void Finish()
    {
        if (_packed.Count > _firstTriangle)
        {
            _meshlets.Add(Describe());
        }

        for (var place = _firstVertex; place < _vertices.Count; place++)
        {
            _placeInMeshlet[_vertices[place]] = NotInMeshlet;
        }

        _firstVertex = _vertices.Count;
        _firstTriangle = _packed.Count;
        _middleSum = default;
        _normalSum = default;
        _touching.Clear();
    }

    private Meshlet Describe()
    {
        var least = _points[_vertices[_firstVertex]];
        var most = least;
        for (var place = _firstVertex; place < _vertices.Count; place++)
        {
            least = Vector3<float>.Min(least, _points[_vertices[place]]);
            most = Vector3<float>.Max(most, _points[_vertices[place]]);
        }

        var center = (least + most) / 2f;
        var radius = 0f;
        for (var place = _firstVertex; place < _vertices.Count; place++)
        {
            radius = Math.Max(radius, Vector3<float>.Distance(center, _points[_vertices[place]]));
        }

        var axis = _normalSum.LengthSquared() > 0 ? Vector3<float>.Normalize(_normalSum) : default;
        return new Meshlet
        {
            Center = center,
            Radius = radius,
            Axis = axis,
            SpreadCosine = MeasureSpread(axis),
            FirstVertex = (uint)_firstVertex,
            FirstTriangle = (uint)_firstTriangle,
            VertexCount = (uint)(_vertices.Count - _firstVertex),
            TriangleCount = (uint)(_packed.Count - _firstTriangle)
        };
    }

    private float MeasureSpread(Vector3<float> axis)
    {
        var spread = 1f;
        for (var place = _firstTriangle; place < _packed.Count; place++)
        {
            var packed = _packed[place];
            var first = _points[_vertices[_firstVertex + (int)(packed & 0xFF)]];
            var second = _points[_vertices[_firstVertex + (int)(packed >> 8 & 0xFF)]];
            var third = _points[_vertices[_firstVertex + (int)(packed >> 16 & 0xFF)]];
            var across = Vector3<float>.Cross(second - first, third - first);
            var length = across.Length();
            if (length > 0)
            {
                spread = Math.Min(spread, Vector3<float>.Dot(axis, across / length));
            }
        }

        return spread;
    }
}
