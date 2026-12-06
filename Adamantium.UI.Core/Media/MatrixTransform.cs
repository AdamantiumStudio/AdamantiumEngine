using Adamantium.Mathematics;

namespace Adamantium.UI.Core.Media;

/// <summary>A transform given as its matrix - one no set of scale, rotation, skew and move puts in their fixed order,
/// such as a geometry's own transform followed by the fit that stretches it into a box. Its values, left as they are,
/// add nothing; set, they apply after the matrix.</summary>
public sealed class MatrixTransform : Transform
{
    public MatrixTransform(Matrix4x4<double> matrix) : base(matrix)
    {
    }
}
