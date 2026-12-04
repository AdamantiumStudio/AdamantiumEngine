using System;
using System.Collections.Generic;
using Adamantium.DarkMatter.Shapes;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>
/// Ground as a collider: heights over a grid, columns along X and rows along Z, centered where the collider stands - a
/// terrain's piece. Its heights are given (<see cref="SetShape"/>), never fitted to the entity's mesh, which may be a
/// coarser drawing of them. It holds no volume, so only a body that does not move by forces - static or kinematic -
/// collides with it; picking meets its cells. Each cell is two triangles, a height that is not a number a hole.
/// </summary>
[ViewModel]
public partial class HeightFieldCollider : Collider
{
    private readonly Dictionary<CameraBase, PlacedCorners> colliderData = new();
    private HeightFieldCollisionShape placedFrom;
    private Matrix4x4F placedBy;
    private Matrix4x4F carry = Matrix4x4F.Identity;
    private Vector3F[] corners = [];
    // The lowest and highest height of the shape they were found for: found again for another, however it came - a copy
    // takes its shape without SetShape.
    private HeightFieldCollisionShape rangeOf;
    private float lowest;
    private float highest;
    private int outlineStep = 1;

    /// <summary>The heights, or null while the collider is empty.</summary>
    [Bindable]
    public partial HeightFieldCollisionShape Shape { get; private set; }

    /// <summary>How <see cref="Shape"/> is carried from its own space to where the collider stands in its entity's: by
    /// the collider's placement.</summary>
    public Matrix4x4F Carry => carry;

    /// <summary>Every how many rows and columns of samples the shown outline draws a line, each line through every sample
    /// along it, so it lies on the ground as it is: 1, every cell's edges; more, a sparser grid - a far piece of ground's,
    /// whose every cell is lines too dense to read - its last row and column always drawn. At least 1; the collider itself
    /// keeps every cell.</summary>
    public int OutlineStep
    {
        get => outlineStep;
        set
        {
            value = Math.Max(value, 1);
            if (outlineStep == value)
            {
                return;
            }

            outlineStep = value;
            MarkOutlineStale();
        }
    }

    /// <summary>Takes <paramref name="shape"/> as the ground; null empties the collider.</summary>
    public void SetShape(HeightFieldCollisionShape shape)
    {
        Shape = shape;
        Reshape();
    }

    public override void ClearData()
    {
        colliderData.Clear();
    }

    public override bool ContainsDataFor(CameraBase camera)
    {
        return colliderData.ContainsKey(camera);
    }

    public override void UpdateForCamera(CameraBase camera)
    {
        if (!colliderData.TryGetValue(camera, out var placed))
        {
            placed = new PlacedCorners();
            colliderData[camera] = placed;
        }

        placed.World = Owner.Transform.GetMetadata(camera).WorldMatrixF;
        if (placed.Corners.Length != corners.Length)
        {
            placed.Corners = new Vector3F[corners.Length];
        }

        for (int i = 0; i < corners.Length; i++)
        {
            placed.Corners[i] = Vector3F.TransformCoordinate(corners[i], placed.World);
        }
    }

    public override ContainmentType IsInsideCameraFrustum(Camera camera)
    {
        if (Shape == null)
        {
            return ContainmentType.Disjoint;
        }

        return camera.Frustum.Contains(colliderData.TryGetValue(camera, out var placed) ? placed.Corners : corners);
    }

    /// <summary>A height field holds its heights: it does not grow round other colliders.</summary>
    public override void Merge(Collider collider) =>
        throw new NotSupportedException("A height field collider holds its heights; it does not grow round other colliders.");

    public override bool Intersects(ref Ray<float> ray, out Vector3F point)
    {
        return IntersectsCarried(ray, carry, out point);
    }

    public override bool IntersectsForCamera(Camera camera, ref Ray<float> ray, out Vector3F point)
    {
        point = Vector3F.Zero;
        return colliderData.TryGetValue(camera, out var placed) && IntersectsCarried(ray, carry * placed.World, out point);
    }

    /// <summary>Ground holds no space: a height field adds nothing to its body's weight.</summary>
    public override double MeasureVolume(Vector3F scale) => 0;

    /// <summary>The box round the carried heights where its entity stands: ground is no convex shape to test.</summary>
    public override IConvexShape<float> GetWorldShape(WorldPosition origin)
    {
        if (Shape == null)
        {
            return null;
        }

        var box = Box();
        return new OrientedBoundingBox<float>(box.Center, (box.Maximum - box.Minimum) * 0.5f, QuaternionF.Identity)
            .Transform(carry * Owner.Transform.GetWorldMatrixF(origin));
    }

    // The heights are given, not fitted: a mesh the entity draws leaves them as they are.
    protected override void FitShape(Mesh mesh)
    {
    }

    protected override void TakeMeshShape(Mesh mesh)
    {
    }

    protected override void FitBox(Bounds box)
    {
    }

    // Heights have no sizes of their own: only their placement is set by hand.
    protected override void WriteSizes(ColliderShapeEdits shape)
    {
    }

    protected override void TakeSizes(ColliderShapeEdits shape)
    {
    }

    protected override Bounds PlaceShape()
    {
        var placement = Placement;
        if (ReferenceEquals(Shape, placedFrom) && placement.Equals(placedBy))
        {
            return Bounds;
        }

        placedFrom = Shape;
        placedBy = placement;
        carry = placement;
        MarkOutlineStale();
        corners = [];
        if (Shape == null)
        {
            return default;
        }

        var box = Box();
        Span<Vector3F> boxCorners = stackalloc Vector3F[8];
        box.GetCorners(boxCorners);
        corners = new Vector3F[boxCorners.Length];
        var minimum = new Vector3F(float.MaxValue);
        var maximum = new Vector3F(float.MinValue);
        for (int i = 0; i < corners.Length; i++)
        {
            corners[i] = Vector3F.TransformCoordinate(boxCorners[i], carry);
            minimum = Vector3F.Min(minimum, corners[i]);
            maximum = Vector3F.Max(maximum, corners[i]);
        }

        return BoundsOf(new BoundingBox<float>(minimum, maximum));
    }

    // Lines along X on every OutlineStep-th row and along Z on every OutlineStep-th column, each from sample to sample, a
    // hole's edges left out.
    protected override Mesh BuildOutline()
    {
        List<Vector3<double>> lines = [];
        var shape = Shape;
        if (shape != null)
        {
            foreach (var row in Stepped(shape.RowCount, outlineStep))
            {
                for (var column = 0; column + 1 < shape.ColumnCount; column++)
                {
                    AddEdge(lines, shape, column, row, column + 1, row);
                }
            }

            foreach (var column in Stepped(shape.ColumnCount, outlineStep))
            {
                for (var row = 0; row + 1 < shape.RowCount; row++)
                {
                    AddEdge(lines, shape, column, row, column, row + 1);
                }
            }
        }

        return new Mesh(PrimitiveType.LineList).SetPoints(lines);
    }

    // Every step-th of count samples from the first, the last always among them.
    private static int[] Stepped(int count, int step)
    {
        if (count <= 0)
        {
            return [];
        }

        var taken = new List<int>(count / step + 2);
        for (var at = 0; at < count - 1; at += step)
        {
            taken.Add(at);
        }

        taken.Add(count - 1);
        return [.. taken];
    }

    private void AddEdge(List<Vector3<double>> lines, HeightFieldCollisionShape shape, int fromColumn, int fromRow,
        int toColumn, int toRow)
    {
        var from = SampleAt(shape, fromColumn, fromRow);
        var to = SampleAt(shape, toColumn, toRow);
        if (float.IsNaN(from.Y) || float.IsNaN(to.Y))
        {
            return;
        }

        lines.Add(Vector3F.TransformCoordinate(from, carry).As<double>());
        lines.Add(Vector3F.TransformCoordinate(to, carry).As<double>());
    }

    // A sample where it stands in the shape's own space: the grid centered on it.
    private static Vector3F SampleAt(HeightFieldCollisionShape shape, int column, int row) => new(
        (column - (shape.ColumnCount - 1) * 0.5f) * shape.SpacingX,
        shape.GetHeight(column, row),
        (row - (shape.RowCount - 1) * 0.5f) * shape.SpacingZ);

    // The box round the heights in the shape's own space; a field all holes is flat at nought.
    private BoundingBox<float> Box()
    {
        if (!ReferenceEquals(rangeOf, Shape))
        {
            FindRange(Shape);
            rangeOf = Shape;
        }

        var halfX = (Shape.ColumnCount - 1) * Shape.SpacingX * 0.5f;
        var halfZ = (Shape.RowCount - 1) * Shape.SpacingZ * 0.5f;
        var low = lowest <= highest ? lowest : 0;
        var high = lowest <= highest ? highest : 0;
        return new BoundingBox<float>(new Vector3F(-halfX, low, -halfZ), new Vector3F(halfX, high, halfZ));
    }

    // The lowest and highest of the heights that are numbers: none, and the lowest stays above the highest.
    private void FindRange(HeightFieldCollisionShape shape)
    {
        lowest = float.MaxValue;
        highest = float.MinValue;
        for (var row = 0; row < shape.RowCount; row++)
        {
            for (var column = 0; column < shape.ColumnCount; column++)
            {
                var height = shape.GetHeight(column, row);
                if (!float.IsNaN(height))
                {
                    lowest = MathF.Min(lowest, height);
                    highest = MathF.Max(highest, height);
                }
            }
        }
    }

    // A ray carried into the heights' own space keeps its lengths along it, so the distance the cells give places the
    // point on the ray as it was.
    private bool IntersectsCarried(Ray<float> ray, Matrix4x4F toWorld, out Vector3F point)
    {
        point = Vector3F.Zero;
        if (Shape == null)
        {
            return false;
        }

        var inverse = Matrix4x4F.Invert(toWorld);
        var local = new Ray<float>(Vector3F.TransformCoordinate(ray.Position, inverse),
            Vector3F.TransformNormal(ray.Direction, inverse));
        if (!Shape.CastRay(local, float.MaxValue, out var distance, out _))
        {
            return false;
        }

        point = ray.Position + ray.Direction * distance;
        return true;
    }
}
