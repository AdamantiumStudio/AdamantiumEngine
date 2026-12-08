using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.Graphics;

namespace Adamantium.ECS.Components;

/// <summary>Up to four tiled surfaces laid over a material close up - grass, earth, rock, snow on a ground - each where
/// <see cref="Material.LayerWeights"/> says: the detail a surface's own maps are too coarse for. A layer does not color
/// the surface; it brightens and darkens its color, bends its normal and roughens it, so one set serves surfaces of
/// any color. Laid by the mesh's place in its parent - across pieces of one parent, not turned or scaled apart, its tiles
/// run on - from each of the three sides, and given way to the surface's own look with distance. The physical model
/// only.</summary>
public sealed class SurfaceLayers
{
    /// <summary>The most layers a set holds: one to each channel of the weights map.</summary>
    public const int MostLayers = 4;

    /// <summary>A set of <paramref name="tiles"/>, each repeating every <paramref name="tileSize"/>, fading out from
    /// <paramref name="fadeDistance"/> times a half to <paramref name="fadeDistance"/> away.</summary>
    /// <param name="tiles">One to <see cref="MostLayers"/> tiles, seamless, with mipmaps: red and green the bend of
    /// the normal, x and y, -1 to 1 as 0 to 1; blue the roughness, twice it, so a half leaves it as it is; alpha the
    /// brightness, twice it, so a half leaves the color as it is.</param>
    /// <param name="tileSize">How far a tile runs before it repeats, in the mesh's units.</param>
    /// <param name="fadeDistance">How far from the eye the layers are gone.</param>
    public SurfaceLayers(IReadOnlyList<Texture> tiles, float tileSize, float fadeDistance)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        if (tiles.Count is 0 or > MostLayers)
            throw new ArgumentOutOfRangeException(nameof(tiles), tiles.Count, $"A set holds 1 to {MostLayers} layers.");
        if (!float.IsFinite(tileSize) || tileSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(tileSize), tileSize, "A tile runs some way.");
        if (!float.IsFinite(fadeDistance) || fadeDistance <= 0)
            throw new ArgumentOutOfRangeException(nameof(fadeDistance), fadeDistance, "The layers are seen some way.");
        if (tiles.Any(tile => tile == null))
            throw new ArgumentException("Every layer needs a tile.", nameof(tiles));

        Tiles = tiles.ToArray();
        TileSize = tileSize;
        FadeDistance = fadeDistance;
    }

    /// <summary>The layers' tiles, in the order of the weights map's red, green, blue and alpha.</summary>
    public IReadOnlyList<Texture> Tiles { get; }

    /// <summary>How far a tile runs before it repeats, in the mesh's units.</summary>
    public float TileSize { get; }

    /// <summary>How far from the eye the layers are gone; they begin to go at half of it.</summary>
    public float FadeDistance { get; }
}
