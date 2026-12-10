using System;
using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>Where a mesh's origin falls on the hexes its surface layers are laid by, on each of the three planes they
/// are read from - the one facing X across z and y, the one facing Y across x and z, the one facing Z across x and y -
/// at their finest scale: the whole hexes, and the place within them. Worked out in double from the mesh's place in its
/// parent, so a piece far out reads the same hexes as its neighbour where they meet. Laid out as the shaders'
/// <c>LayerOrigin</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct LayerOrigin
{
    /// <summary>How many hexes a tile's width holds (the shaders' <c>HexesPerTile</c>).</summary>
    public const double HexesPerTile = 2;

    /// <summary>The whole hexes on the planes facing X (x, y) and Y (z, w).</summary>
    public readonly Vector4<int> Hexes;

    /// <summary>The place within them, 0 to 1, laid out as <see cref="Hexes"/>.</summary>
    public readonly Vector4F Within;

    /// <summary>The whole hexes on the plane facing Z.</summary>
    public readonly Vector2<int> HexesFacingZ;

    /// <summary>The place within them, 0 to 1.</summary>
    public readonly Vector2F WithinFacingZ;

    private LayerOrigin(Vector4<int> hexes, Vector4F within, Vector2<int> hexesFacingZ, Vector2F withinFacingZ)
    {
        Hexes = hexes;
        Within = within;
        HexesFacingZ = hexesFacingZ;
        WithinFacingZ = withinFacingZ;
    }

    /// <summary>Where <paramref name="origin"/> falls on the hexes of tiles <paramref name="tileSize"/> wide.</summary>
    public static LayerOrigin Of(Vector3<double> origin, double tileSize)
    {
        var facingX = Skewed(origin.Z / tileSize, origin.Y / tileSize);
        var facingY = Skewed(origin.X / tileSize, origin.Z / tileSize);
        var facingZ = Skewed(origin.X / tileSize, origin.Y / tileSize);
        return new LayerOrigin(
            new Vector4<int>(Whole(facingX.X), Whole(facingX.Y), Whole(facingY.X), Whole(facingY.Y)),
            new Vector4F(Fraction(facingX.X), Fraction(facingX.Y), Fraction(facingY.X), Fraction(facingY.Y)),
            new Vector2<int>(Whole(facingZ.X), Whole(facingZ.Y)),
            new Vector2F(Fraction(facingZ.X), Fraction(facingZ.Y)));
    }

    // A place on a plane, in tiles, on the grid of triangles the hexes' corners lie on (the shaders' HexTileOf).
    private static Vector2<double> Skewed(double a, double b) =>
        new(a * HexesPerTile, (-a / Math.Sqrt(3) + 2 * b / Math.Sqrt(3)) * HexesPerTile);

    private static int Whole(double skewed) => (int)Math.Floor(skewed);

    private static float Fraction(double skewed) => (float)(skewed - Math.Floor(skewed));
}
