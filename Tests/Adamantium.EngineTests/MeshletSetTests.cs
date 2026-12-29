using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using NUnit.Framework;
using SolidShapes = Adamantium.ProceduralGeometry.Shapes.Shapes;

namespace Adamantium.EngineTests;

/// <summary>A mesh split into meshlets: nothing of it lost, and each meshlet's bounds true.</summary>
[TestFixture]
public class MeshletSetTests
{
    private const float Rounding = 1e-4f;

    private static readonly string[] Shapes = ["Torus", "Sphere", "Fan", "Loose", "Apart"];

    [TestCaseSource(nameof(Shapes))]
    public void EveryTriangle_IsInOneMeshlet_TurnedAsItWas(string shape)
    {
        var (points, triangles) = Make(shape);

        var set = MeshletSet.Split(points, triangles);

        Assert.That(CornersOf(set).Select(FromLeast).Order(),
            Is.EqualTo(InThrees(triangles).Select(FromLeast).Order()));
    }

    [TestCaseSource(nameof(Shapes))]
    public void AMeshlet_IsNoLargerThanItMayBe_AndNamesItsOwnVerticesOnly(string shape)
    {
        var (points, triangles) = Make(shape);

        var set = MeshletSet.Split(points, triangles);

        var nextVertex = 0u;
        var nextTriangle = 0u;
        foreach (var meshlet in set.Meshlets)
        {
            Assert.That(meshlet.FirstVertex, Is.EqualTo(nextVertex));
            Assert.That(meshlet.FirstTriangle, Is.EqualTo(nextTriangle));
            Assert.That(meshlet.VertexCount, Is.InRange(3, MeshletSet.MaxVertices));
            Assert.That(meshlet.TriangleCount, Is.InRange(1, MeshletSet.MaxTriangles));
            nextVertex += meshlet.VertexCount;
            nextTriangle += meshlet.TriangleCount;
            var own = set.Vertices.AsSpan((int)meshlet.FirstVertex, (int)meshlet.VertexCount).ToArray();
            Assert.That(own, Is.Unique);
            foreach (var packed in set.Triangles.AsSpan((int)meshlet.FirstTriangle, (int)meshlet.TriangleCount))
            {
                Assert.That(Math.Max(packed & 0xFF, Math.Max(packed >> 8 & 0xFF, packed >> 16)),
                    Is.LessThan(meshlet.VertexCount));
            }
        }

        Assert.That(nextVertex, Is.EqualTo(set.Vertices.Length));
        Assert.That(nextTriangle, Is.EqualTo(set.Triangles.Length));
    }

    [TestCaseSource(nameof(Shapes))]
    public void AMeshletsBounds_HoldItsVertices_AndTheWaysItsTrianglesFace(string shape)
    {
        var (points, triangles) = Make(shape);

        var set = MeshletSet.Split(points, triangles);

        foreach (var meshlet in set.Meshlets)
        {
            foreach (var vertex in set.Vertices.AsSpan((int)meshlet.FirstVertex, (int)meshlet.VertexCount))
            {
                Assert.That(Vector3F.Distance(points[vertex], meshlet.Center),
                    Is.LessThanOrEqualTo(meshlet.Radius + Rounding));
            }

            foreach (var corners in CornersOf(set, meshlet))
            {
                var across = Vector3F.Cross(points[corners[1]] - points[corners[0]],
                    points[corners[2]] - points[corners[0]]);
                if (across.Length() > 0)
                {
                    Assert.That(Vector3F.Dot(across / across.Length(), meshlet.Axis),
                        Is.GreaterThanOrEqualTo(meshlet.SpreadCosine - Rounding));
                }
            }
        }
    }

    // What the split is for: few meshlets, each small and seen from one side.
    [TestCase("Torus")]
    [TestCase("Sphere")]
    public void ASmoothMesh_IsSplitIntoFullMeshlets_ThatFaceOneWay(string shape)
    {
        var (points, triangles) = Make(shape);

        var set = MeshletSet.Split(points, triangles);

        TestContext.Out.WriteLine($"{triangles.Length / 3} triangles, {set.Meshlets.Length} meshlets, "
                                  + $"{set.Vertices.Length / (float)set.Meshlets.Length:0.0} vertices and "
                                  + $"{set.Triangles.Length / (float)set.Meshlets.Length:0.0} triangles each");
        Assert.Multiple(() =>
        {
            Assert.That(set.Vertices.Length / (float)set.Meshlets.Length,
                Is.GreaterThan(0.8f * MeshletSet.MaxVertices));
            Assert.That(set.Meshlets.Average(meshlet => meshlet.SpreadCosine), Is.GreaterThan(0.7f));
        });
    }

    [Test]
    public void NoTriangles_MakeNoMeshlets()
    {
        var set = MeshletSet.Split([], []);

        Assert.That(set.Meshlets, Is.Empty);
        Assert.That(set.Triangles, Is.Empty);
    }

    [Test]
    public void ATriangleWithACornerNamedTwice_IsLeftOut()
    {
        var set = MeshletSet.Split([default, Vector3F.UnitX, Vector3F.UnitY], [0, 1, 1, 0, 1, 2]);

        Assert.That(set.Meshlets.Single().TriangleCount, Is.EqualTo(1));
    }

    [Test]
    public void ATriangleWithACornerThatIsNoPoint_IsLeftOut()
    {
        var set = MeshletSet.Split([default, Vector3F.UnitX, Vector3F.UnitY], [0, 1, 3, 0, 1, 2]);

        Assert.That(set.Meshlets.Single().TriangleCount, Is.EqualTo(1));
        Assert.That(MeshletSet.Split([], [0, 1, 2]).Meshlets, Is.Empty);
    }

    // As the views of a scene ask for them, each by itself.
    [Test]
    public void AMesh_IsSplitAgainOnlyOnceItChanges()
    {
        var mesh = new Mesh().SetPoints([Vector3<double>.Zero, Vector3<double>.UnitX, Vector3<double>.UnitY])
            .SetIndices([0, 1, 2]);
        var first = mesh.GetMeshlets();

        Assert.That(mesh.GetMeshlets(), Is.SameAs(first));

        mesh.SetIndices([0, 1, 2, 0, 2, 1]);

        Assert.That(mesh.GetMeshlets().Triangles, Has.Length.EqualTo(2));

        mesh.SetTopology(PrimitiveType.LineList);

        Assert.That(mesh.GetMeshlets().Triangles, Is.Empty);
    }

    // Each way a mesh is changed in place.
    [Test]
    public void AMeshRemade_IsSplitAgain()
    {
        var mesh = new Mesh().SetPoints([Vector3<double>.Zero, Vector3<double>.UnitX, Vector3<double>.UnitY,
            Vector3<double>.Zero, Vector3<double>.UnitX, Vector3<double>.UnitZ]);
        var loose = mesh.GetMeshlets();
        mesh.GenerateBasicIndices();
        var listed = mesh.GetMeshlets();
        mesh.Optimize();
        var joined = mesh.GetMeshlets();
        mesh.ReverseWinding();
        var turned = mesh.GetMeshlets();

        Assert.Multiple(() =>
        {
            Assert.That(listed, Is.Not.SameAs(loose));
            Assert.That(loose.Vertices, Has.Length.EqualTo(6));
            Assert.That(joined.Vertices, Has.Length.EqualTo(4));
            Assert.That(turned.Meshlets[0].Axis, Is.EqualTo(-joined.Meshlets[0].Axis));
        });
    }

    private static (Vector3F[] Points, int[] Triangles) Make(string shape) => shape switch
    {
        "Fan" => MakeFan(20_000),
        "Torus" => Of(SolidShapes.Torus.GenerateGeometry(GeometryType.Solid, 2, 0.6, 64)),
        "Sphere" => Of(SolidShapes.Sphere.GenerateGeometry(GeometryType.Solid, SphereType.UVSphere, 2, 64)),
        "Loose" => MakeLoose(0.1f),
        _ => MakeLoose(100)
    };

    private static (Vector3F[] Points, int[] Triangles) Of(Mesh mesh)
    {
        mesh.Optimize();
        return ([.. mesh.Points.Select(point => point.As<float>())], mesh.GatherTriangles());
    }

    // A disc: every triangle meets the others in the middle.
    private static (Vector3F[] Points, int[] Triangles) MakeFan(int count)
    {
        var points = new Vector3F[count + 1];
        var triangles = new int[3 * count];
        for (var edge = 0; edge < count; edge++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * edge / count);
            points[edge + 1] = new Vector3F(cosine, sine, 0);
            triangles[3 * edge + 1] = edge + 1;
            triangles[3 * edge + 2] = (edge + 1) % count + 1;
        }

        return (points, triangles);
    }

    // Triangles that share no vertex, scattered over a box of the given side.
    private static (Vector3F[] Points, int[] Triangles) MakeLoose(float side)
    {
        const int count = 500;
        var random = new Random(7);
        var points = new Vector3F[3 * count];
        for (var triangle = 0; triangle < count; triangle++)
        {
            var at = new Vector3F(random.NextSingle(), random.NextSingle(), random.NextSingle()) * side;
            for (var corner = 0; corner < 3; corner++)
            {
                points[3 * triangle + corner] =
                    at + new Vector3F(random.NextSingle(), random.NextSingle(), random.NextSingle()) * 0.1f;
            }
        }

        return (points, [.. Enumerable.Range(0, points.Length)]);
    }

    private static IEnumerable<int[]> CornersOf(MeshletSet set) =>
        set.Meshlets.SelectMany(meshlet => CornersOf(set, meshlet));

    private static IEnumerable<int[]> CornersOf(MeshletSet set, Meshlet meshlet)
    {
        for (var triangle = meshlet.FirstTriangle; triangle < meshlet.FirstTriangle + meshlet.TriangleCount; triangle++)
        {
            var packed = set.Triangles[triangle];
            yield return
            [
                (int)set.Vertices[meshlet.FirstVertex + (packed & 0xFF)],
                (int)set.Vertices[meshlet.FirstVertex + (packed >> 8 & 0xFF)],
                (int)set.Vertices[meshlet.FirstVertex + (packed >> 16 & 0xFF)]
            ];
        }
    }

    private static IEnumerable<int[]> InThrees(int[] triangles) =>
        triangles.Chunk(3).Where(corners => corners.Distinct().Count() == 3);

    // The same triangle turned the same way, whichever corner it starts from.
    private static string FromLeast(int[] corners)
    {
        var least = Array.IndexOf(corners, corners.Min());
        return $"{corners[least]} {corners[(least + 1) % 3]} {corners[(least + 2) % 3]}";
    }
}
