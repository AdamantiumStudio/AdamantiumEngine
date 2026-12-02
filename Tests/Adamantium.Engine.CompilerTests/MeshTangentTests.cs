using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.CompilerTests;

/// <summary>A mesh's tangents are built as MikkTSpace builds them: each triangle counts at a vertex by its angle there.
/// </summary>
[TestFixture]
public class MeshTangentTests
{
    // One vertex shared by a wide triangle whose u runs along x and a thin sliver whose u runs along y: the wide one,
    // ninety degrees against about six, turns the tangent; summed alike, the two would split it at forty-five degrees.
    [Test]
    public void AVertexsTangent_FollowsItsTrianglesByTheirAngles()
    {
        var mesh = new Mesh(PrimitiveType.TriangleList);
        mesh.SetPoints([
            new Vector3<double>(0, 0, 0), new Vector3<double>(1, 0, 0), new Vector3<double>(0, 1, 0),
            new Vector3<double>(-1, -0.05, 0), new Vector3<double>(-1, 0.05, 0)
        ]);
        mesh.SetIndices([0, 1, 2, 0, 3, 4]);
        mesh.SetNormals([Vector3F.UnitZ, Vector3F.UnitZ, Vector3F.UnitZ, Vector3F.UnitZ, Vector3F.UnitZ]);
        mesh.SetUVs(0, [
            new Vector2F(0, 0), new Vector2F(1, 0), new Vector2F(0, 1),
            new Vector2F(-0.05f, 1), new Vector2F(0.05f, 1)
        ]);

        mesh.CalculateTangentsAndBinormals();

        var tangent = mesh.Tangents[0];
        Assert.Multiple(() =>
        {
            Assert.That(tangent.X, Is.GreaterThan(0.99f), $"turned by the wide triangle, not split: {tangent}");
            Assert.That(new Vector3F(tangent.X, tangent.Y, tangent.Z).Length(), Is.EqualTo(1f).Within(1e-5f));
        });
    }
}
