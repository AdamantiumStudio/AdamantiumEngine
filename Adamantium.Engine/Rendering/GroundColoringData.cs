using System;
using System.Runtime.InteropServices;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>A ground's coloring (<see cref="GroundColoring"/>) as the lit passes read it from the frame's colorings. Laid
/// out as the shaders' <c>GroundColoring</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GroundColoringData
{
    public readonly Vector4F Grass;
    public readonly Vector4F Earth;
    public readonly Vector4F Rock;
    public readonly Vector4F Snow;
    public readonly Vector4F Sand;

    /// <summary>Earth from, to; snow from, to - shares of the reach.</summary>
    public readonly Vector4F Heights;

    /// <summary>Rock from, to; snow slides from, to - steepnesses.</summary>
    public readonly Vector4F Steepnesses;

    /// <summary>Sand from, to, metres over the sea; the sea's level; 1 where there is a sea.</summary>
    public readonly Vector4F Shore;

    /// <summary>x: how far the ground reaches up or down; yzw: unused.</summary>
    public readonly Vector4F Reach;

    /// <summary>Its finer relief: x the broadest bumps' wavelength, y their height, both in metres; z how many octaves;
    /// w: unused.</summary>
    public readonly Vector4F Detail;

    public GroundColoringData(GroundColoring coloring)
    {
        Grass = new Vector4F(coloring.Grass, 1);
        Earth = new Vector4F(coloring.Earth, 1);
        Rock = new Vector4F(coloring.Rock, 1);
        Snow = new Vector4F(coloring.Snow, 1);
        Sand = new Vector4F(coloring.Sand, 1);
        Heights = new Vector4F(coloring.Earthen.X, coloring.Earthen.Y, coloring.Snowy.X, coloring.Snowy.Y);
        Steepnesses = new Vector4F(coloring.Rocky.X, coloring.Rocky.Y, coloring.SnowSlides.X, coloring.SnowSlides.Y);
        Shore = new Vector4F(coloring.Sandy.X, coloring.Sandy.Y, coloring.SeaLevel, coloring.HasSea ? 1 : 0);
        Reach = new Vector4F(coloring.Reach, 0, 0, 0);
        var octaves = coloring.DetailWavelength > 0 ? Math.Clamp(coloring.DetailOctaves, 0, GroundColoring.MostDetailOctaves) : 0;
        Detail = new Vector4F(coloring.DetailWavelength, coloring.DetailHeight, octaves, 0);
    }
}
